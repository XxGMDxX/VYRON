using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GPUControlLab
{
    internal sealed class FanCurveEditor : Control
    {
        private List<UnifiedFanManager.CurvePoint> _points =
            UnifiedFanManager.FanEndpoint.DefaultCurve();

        private int _selected = -1;

        public event EventHandler CurveChanged;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<UnifiedFanManager.CurvePoint> Points
        {
            get => _points;
            set
            {
                _points = value ?? UnifiedFanManager.FanEndpoint.DefaultCurve();
                Invalidate();
            }
        }

        public FanCurveEditor()
        {
            DoubleBuffered = true;
            BackColor = SystemColors.Window;
            ForeColor = SystemColors.ControlText;
            MinimumSize = new Size(300, 160);

            MouseDown += OnMouseDownInternal;
            MouseMove += OnMouseMoveInternal;
            MouseUp += delegate { _selected = -1; };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Rectangle r = ClientRectangle;
            r.Inflate(-34, -24);

            Color gridColor = BackColor.GetBrightness() < 0.5f
                ? Color.FromArgb(80, 80, 80)
                : SystemColors.ControlLight;
            Color axisColor = BackColor.GetBrightness() < 0.5f
                ? Color.FromArgb(155, 155, 155)
                : SystemColors.ControlDark;
            Color textColor = BackColor.GetBrightness() < 0.5f
                ? Color.Gainsboro
                : SystemColors.GrayText;
            using var grid = new Pen(gridColor);
            using var axis = new Pen(axisColor);
            using var curve = new Pen(SystemColors.Highlight, 2f);
            using var pointBrush = new SolidBrush(SystemColors.Highlight);
            using var textBrush = new SolidBrush(textColor);

            for (int i = 0; i <= 5; i++)
            {
                int y = r.Bottom - i * r.Height / 5;
                e.Graphics.DrawLine(grid, r.Left, y, r.Right, y);
                e.Graphics.DrawString((i * 20) + "%", Font, textBrush, 2, y - 7);
            }

            for (int t = 30; t <= 90; t += 10)
            {
                int x = TempToX(t, r);
                e.Graphics.DrawLine(grid, x, r.Top, x, r.Bottom);
                e.Graphics.DrawString(t.ToString(), Font, textBrush, x - 8, r.Bottom + 5);
            }

            e.Graphics.DrawRectangle(axis, r);

            var pts = _points.OrderBy(p => p.Temperature).ToList();
            if (pts.Count == 0) return;

            Point[] draw = pts.Select(p => new Point(TempToX(p.Temperature, r), PercentToY(p.Percent, r))).ToArray();
            if (draw.Length > 1)
                e.Graphics.DrawLines(curve, draw);

            for (int i = 0; i < draw.Length; i++)
            {
                e.Graphics.FillEllipse(pointBrush, draw[i].X - 5, draw[i].Y - 5, 10, 10);
            }
        }

        private int TempToX(int temp, Rectangle r)
        {
            float normalized = (Math.Clamp(temp, 20, 100) - 20f) / 80f;
            return r.Left + (int)(normalized * r.Width);
        }

        private int PercentToY(int pct, Rectangle r)
        {
            float normalized = Math.Clamp(pct, 0, 100) / 100f;
            return r.Bottom - (int)(normalized * r.Height);
        }

        private int XToTemp(int x, Rectangle r)
        {
            float n = Math.Clamp((x - r.Left) / (float)Math.Max(1, r.Width), 0, 1);
            return (int)Math.Round(20 + n * 80);
        }

        private int YToPercent(int y, Rectangle r)
        {
            float n = Math.Clamp((r.Bottom - y) / (float)Math.Max(1, r.Height), 0, 1);
            return (int)Math.Round(n * 100);
        }

        private void OnMouseDownInternal(object sender, MouseEventArgs e)
        {
            Rectangle r = ClientRectangle;
            r.Inflate(-34, -24);

            var sorted = _points.OrderBy(p => p.Temperature).ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                int x = TempToX(sorted[i].Temperature, r);
                int y = PercentToY(sorted[i].Percent, r);

                if (Math.Abs(e.X - x) <= 10 && Math.Abs(e.Y - y) <= 10)
                {
                    _selected = _points.IndexOf(sorted[i]);
                    return;
                }
            }

            if (e.Button == MouseButtons.Left)
            {
                _points.Add(new UnifiedFanManager.CurvePoint(
                    XToTemp(e.X, r),
                    YToPercent(e.Y, r)));
                CurveChanged?.Invoke(this, EventArgs.Empty);
                Invalidate();
            }
        }

        private void OnMouseMoveInternal(object sender, MouseEventArgs e)
        {
            if (_selected < 0 || e.Button != MouseButtons.Left)
                return;

            Rectangle r = ClientRectangle;
            r.Inflate(-34, -24);

            _points[_selected].Temperature = XToTemp(e.X, r);
            _points[_selected].Percent = YToPercent(e.Y, r);

            CurveChanged?.Invoke(this, EventArgs.Empty);
            Invalidate();
        }
    }
}
