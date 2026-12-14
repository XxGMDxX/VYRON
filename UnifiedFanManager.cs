using System;
using System.Collections.Generic;
using System.Linq;

namespace GPUControlLab
{
    internal sealed class UnifiedFanManager
    {
        public enum FanBackend
        {
            Nvml,
            Nvapi,
            MotherboardPawn,
            AmdAdlx,
            AmdAdl,
            IntelIgcl,
            SuperIo,
            EmbeddedController,
            FintekNative
            ,DellSmm
        }

        public enum FanMode
        {
            Auto,
            Manual,
            Curve
        }

        public interface IFanEndpointDriver
        {
            string BackendName { get; }
            void Refresh(FanEndpoint endpoint);
            bool SetManual(FanEndpoint endpoint, int percent, out string message);
            bool SetAuto(FanEndpoint endpoint, out string message);
        }

        public sealed class CurvePoint
        {
            public int Temperature;
            public int Percent;

            public CurvePoint(int temperature, int percent)
            {
                Temperature = temperature;
                Percent = percent;
            }

            public override string ToString() => $"{Temperature}C={Percent}%";
        }

        public sealed class FanEndpoint
        {
            public string Key;
            public string DisplayName;
            public string Subtitle;
            public FanBackend Backend;
            public int BackendIndex;
            public IFanEndpointDriver Driver;
            public FanMode Mode = FanMode.Auto;
            public int ManualPercent = 50;
            public List<CurvePoint> Curve = DefaultCurve();
            public string TemperatureSource = "gpu:selected";
            public bool ManualSupported;
            public bool CurveSupported;
            public string CurveSupportReason = "No verificado";
            public int? LastCommandPercent;
            public float? Rpm;
            public float? ReportedPercent;

            public static List<CurvePoint> DefaultCurve() => new List<CurvePoint>
            {
                new CurvePoint(30, 25),
                new CurvePoint(40, 30),
                new CurvePoint(50, 40),
                new CurvePoint(60, 55),
                new CurvePoint(70, 70),
                new CurvePoint(80, 90),
                new CurvePoint(85, 100)
            };

            public static List<CurvePoint> CreateProfile(string name)
            {
                switch (name)
                {
                    case "Silencioso":
                        return new List<CurvePoint> { new CurvePoint(35, 20), new CurvePoint(50, 30), new CurvePoint(65, 45), new CurvePoint(75, 65), new CurvePoint(85, 100) };
                    case "Rendimiento":
                        return new List<CurvePoint> { new CurvePoint(30, 35), new CurvePoint(45, 50), new CurvePoint(60, 70), new CurvePoint(70, 85), new CurvePoint(80, 100) };
                    default:
                        return new List<CurvePoint> { new CurvePoint(30, 25), new CurvePoint(45, 35), new CurvePoint(60, 55), new CurvePoint(70, 75), new CurvePoint(80, 100) };
                }
            }
        }

        public readonly List<FanEndpoint> Fans = new List<FanEndpoint>();

        public int RestoreAllToAuto()
        {
            int restored = 0;
            foreach (FanEndpoint fan in Fans)
            {
                if (fan == null || fan.Driver == null || !fan.LastCommandPercent.HasValue)
                    continue;

                try
                {
                    if (fan.Driver.SetAuto(fan, out _))
                    {
                        fan.Mode = FanMode.Auto;
                        fan.LastCommandPercent = null;
                        restored++;
                    }
                }
                catch
                {
                    // Continue restoring the remaining endpoints during shutdown.
                }
            }
            return restored;
        }

        public static int EvaluateCurve(IReadOnlyList<CurvePoint> points, float temperature)
        {
            if (points == null || points.Count == 0)
                return 100;

            var sorted = points.OrderBy(p => p.Temperature).ToList();

            if (temperature <= sorted[0].Temperature)
                return Clamp(sorted[0].Percent);

            if (temperature >= sorted[^1].Temperature)
                return Clamp(sorted[^1].Percent);

            for (int i = 0; i < sorted.Count - 1; i++)
            {
                var a = sorted[i];
                var b = sorted[i + 1];

                if (temperature >= a.Temperature && temperature <= b.Temperature)
                {
                    float range = b.Temperature - a.Temperature;
                    if (range <= 0) return Clamp(b.Percent);

                    float t = (temperature - a.Temperature) / range;
                    return Clamp((int)Math.Round(a.Percent + (b.Percent - a.Percent) * t));
                }
            }

            return 100;
        }

        private static int Clamp(int value) => Math.Clamp(value, 0, 100);
    }
}
