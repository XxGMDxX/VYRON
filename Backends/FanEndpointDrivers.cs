using System;

namespace GPUControlLab.Backends
{
    internal sealed class DellSmmFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly DellSmmFanBackend _backend;
        private readonly int _fanIndex;

        public string BackendName => "Dell SMM/ACPI";

        public DellSmmFanEndpointDriver(DellSmmFanBackend backend, int fanIndex)
        {
            _backend = backend;
            _fanIndex = fanIndex;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_backend.TryGetFanRpm(_fanIndex, out float rpm)) endpoint.Rpm = rpm;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
            => _backend.SetManual(percent, out message);

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
            => _backend.SetAuto(out message);
    }

    internal sealed class NvmlFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly NvmlNative _nvml;
        private readonly NvapiDirect _nvapi;
        private readonly IntPtr _device;
        private readonly int _gpuIndex;
        private readonly uint _fanIndex;

        public string BackendName => "NVIDIA NVML";

        public NvmlFanEndpointDriver(NvmlNative nvml, NvapiDirect nvapi, IntPtr device, int gpuIndex, uint fanIndex)
        {
            _nvml = nvml;
            _nvapi = nvapi;
            _device = device;
            _gpuIndex = gpuIndex;
            _fanIndex = fanIndex;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_nvml.TryGetFanSpeed(_device, _fanIndex, out uint pct, out _))
                endpoint.ReportedPercent = pct;

            // NVML frequently exposes PWM but not tach RPM. Keep the existing
            // NVAPI tach fallback behind the endpoint driver instead of the UI.
            if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState state, out _))
                endpoint.Rpm = state.Rpm;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            if (!_nvml.IsAvailable || _device == IntPtr.Zero || !_nvml.CanWriteFanSpeed)
            {
                message = "Unsupported: NVML fan-write capability or device is unavailable.";
                return false;
            }
            int status = _nvml.SetFanSpeed(_device, _fanIndex, (uint)Math.Clamp(percent, 0, 100));
            message = _nvml.Describe(status);
            return status == NvmlNative.Success;
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            if (!_nvml.IsAvailable || _device == IntPtr.Zero || !_nvml.CanRestoreFanDefault)
            {
                message = "Unsupported: NVML fan-restore capability or device is unavailable.";
                return false;
            }
            int status = _nvml.RestoreFan(_device, _fanIndex);
            message = _nvml.Describe(status);
            return status == NvmlNative.Success;
        }
    }

    internal sealed class NvapiFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly NvapiDirect _nvapi;
        private readonly int _gpuIndex;

        public string BackendName => "NVIDIA NVAPI";

        public NvapiFanEndpointDriver(NvapiDirect nvapi, int gpuIndex)
        {
            _nvapi = nvapi;
            _gpuIndex = gpuIndex;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_nvapi.TryGetFanState(_gpuIndex, out NvapiDirect.FanState state, out _))
            {
                endpoint.Rpm = state.Rpm;
                endpoint.ReportedPercent = state.CurrentLevel;
            }
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            if (!_nvapi.IsAvailable || !_nvapi.CanWriteFanControl)
            {
                message = "Unsupported: NVAPI fan-write capability is unavailable.";
                return false;
            }
            int status = _nvapi.SetFan(_gpuIndex, false, (uint)Math.Clamp(percent, 0, 100), out message);
            return status == NvapiDirect.Ok;
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            if (!_nvapi.IsAvailable || !_nvapi.CanWriteFanControl)
            {
                message = "Unsupported: NVAPI fan-restore capability is unavailable.";
                return false;
            }
            int status = _nvapi.SetFan(_gpuIndex, true, 0, out message);
            return status == NvapiDirect.Ok;
        }
    }

    internal sealed class NvapiLegacyTachFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly NvapiDirect _nvapi;
        private readonly int _gpuIndex;

        public string BackendName => "NVIDIA NVAPI legacy tachometer";

        public NvapiLegacyTachFanEndpointDriver(NvapiDirect nvapi, int gpuIndex)
        {
            _nvapi = nvapi;
            _gpuIndex = gpuIndex;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_nvapi.ProbeLegacyTach(_gpuIndex, out uint rpm) == NvapiDirect.Ok)
                endpoint.Rpm = rpm;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            message = "Este endpoint legado solo expone lectura de RPM; el driver no ofrece control PWM.";
            return false;
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            message = "Este endpoint legado solo expone lectura de RPM.";
            return false;
        }
    }

    internal sealed class NvapiLegacyControlFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly NvapiDirect _nvapi;
        private readonly int _gpuIndex;

        public string BackendName => "NVIDIA NVAPI legacy control";

        public NvapiLegacyControlFanEndpointDriver(NvapiDirect nvapi, int gpuIndex)
        {
            _nvapi = nvapi;
            _gpuIndex = gpuIndex;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_nvapi.ProbeLegacyTach(_gpuIndex, out uint rpm) == NvapiDirect.Ok)
                endpoint.Rpm = rpm;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            if (!_nvapi.IsAvailable || !_nvapi.CanWriteFanControl)
            {
                message = "Unsupported: NVAPI legacy fan-write capability is unavailable.";
                return false;
            }
            int status = _nvapi.SetFan(_gpuIndex, false, (uint)Math.Clamp(percent, 0, 100), out message);
            return status == NvapiDirect.Ok;
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            if (!_nvapi.IsAvailable || !_nvapi.CanWriteFanControl)
            {
                message = "Unsupported: NVAPI legacy fan-restore capability is unavailable.";
                return false;
            }
            int status = _nvapi.SetFan(_gpuIndex, true, 0, out message);
            return status == NvapiDirect.Ok;
        }
    }

    internal sealed class MotherboardFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly MotherboardPawnBackend _motherboard;
        private readonly int _controlId;

        public string BackendName => "PawnIO / LibreHardwareMonitor";

        public MotherboardFanEndpointDriver(MotherboardPawnBackend motherboard, int controlId)
        {
            _motherboard = motherboard;
            _controlId = controlId;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_controlId >= 0 && _controlId < _motherboard.Controls.Count)
                endpoint.ReportedPercent = _motherboard.Controls[_controlId].Sensor.Value;

            if (_controlId >= 0 && _controlId < _motherboard.Fans.Count)
                endpoint.Rpm = _motherboard.Fans[_controlId].Sensor.Value;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            return _motherboard.SetManual(_controlId, Math.Clamp(percent, 0, 100), out message);
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            return _motherboard.SetDefault(_controlId, out message);
        }
    }

    internal sealed class AmdAdlFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly AmdAdlNative _adl;
        private readonly AmdAdlNative.Adapter _adapter;

        public string BackendName => "AMD ADL";

        public AmdAdlFanEndpointDriver(AmdAdlNative adl, AmdAdlNative.Adapter adapter)
        {
            _adl = adl;
            _adapter = adapter;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_adapter.CanReadFanPercent && _adl.TryGetFanPercent(_adapter, out float pct, out _))
                endpoint.ReportedPercent = pct;

            if (_adapter.CanReadFanRpm && _adl.TryGetFanRpm(_adapter, out float rpm, out _))
                endpoint.Rpm = rpm;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            return _adl.SetFanPercent(_adapter, Math.Clamp(percent, 0, 100), out message);
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            return _adl.RestoreFanDefault(_adapter, out message);
        }
    }

    internal sealed class IntelIgclFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly IntelIgclNative _igcl;
        private readonly IntelIgclNative.Adapter _adapter;
        private readonly IntelIgclNative.Fan _fan;
        public string BackendName => "Intel IGCL";
        public IntelIgclFanEndpointDriver(IntelIgclNative igcl, IntelIgclNative.Adapter adapter, IntelIgclNative.Fan fan)
        { _igcl = igcl; _adapter = adapter; _fan = fan; }
        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            if (_igcl.TryGetTelemetry(_adapter, out var telemetry, out _) && _fan.Index >= 0 && _fan.Index < telemetry.FanRpm.Count && telemetry.FanRpm[_fan.Index] >= 0)
                endpoint.Rpm = (float)telemetry.FanRpm[_fan.Index];
        }
        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
            => _igcl.TrySetFanPercent(_adapter, _fan, Math.Clamp(percent, 0, 100), out message);
        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
            => _igcl.TrySetFanDefault(_adapter, _fan, out message);
    }

    internal sealed class FintekNativeFanEndpointDriver : UnifiedFanManager.IFanEndpointDriver
    {
        private readonly FintekReadProbeBackend _fintek;
        private readonly int _channel;

        public string BackendName => "Fintek F71869A native";

        public FintekNativeFanEndpointDriver(FintekReadProbeBackend fintek, int channel)
        {
            _fintek = fintek;
            _channel = channel;
        }

        public void Refresh(UnifiedFanManager.FanEndpoint endpoint)
        {
            _fintek.RefreshDirectTelemetry();
            if (_channel < 0 || _channel >= _fintek.Fans.Count)
                return;

            var fan = _fintek.Fans[_channel];
            endpoint.Rpm = fan.DecodedRpm ?? fan.LhmRpm;
            endpoint.ReportedPercent = fan.DutyPercent;
        }

        public bool SetManual(UnifiedFanManager.FanEndpoint endpoint, int percent, out string message)
        {
            return _fintek.SetPercent(_channel, Math.Clamp(percent, 0, 100), out message);
        }

        public bool SetAuto(UnifiedFanManager.FanEndpoint endpoint, out string message)
        {
            // "Auto" for the experimental Fintek path means restore the exact state
            // captured before GPULAB first touched this channel.
            return _fintek.RestoreChannel(_channel, out message);
        }
    }

}
