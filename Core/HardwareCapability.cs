using System;

namespace GPUControlLab.Core
{
    internal enum HardwareDeviceKind
    {
        Unknown,
        Cpu,
        Gpu,
        Motherboard,
        Controller
    }

    internal enum HardwareVendor
    {
        Unknown,
        Nvidia,
        Amd,
        Intel,
        Other
    }

    [Flags]
    internal enum HardwareCapability : long
    {
        None = 0,
        Identity = 1 << 0,
        TemperatureRead = 1 << 1,
        CoreClockRead = 1 << 2,
        MemoryClockRead = 1 << 3,
        UtilizationRead = 1 << 4,
        VramRead = 1 << 5,
        PowerRead = 1 << 6,
        PowerLimitRead = 1 << 7,
        VbiosRead = 1 << 8,
        FanRpmRead = 1 << 9,
        FanPwmRead = 1 << 10,
        FanPwmWrite = 1 << 11,
        FanAutoRestore = 1 << 12,
        CoreClockOffsetRead = 1 << 13,
        CoreClockOffsetWrite = 1 << 14,
        MemoryClockOffsetRead = 1 << 15,
        MemoryClockOffsetWrite = 1 << 16,
        OpenClCompute = 1 << 17,
        FanCurve = 1 << 18,
        HotspotTemperatureRead = 1 << 19,
        VoltageRead = 1 << 20,
        IntakeTemperatureRead = 1 << 21,
        ManualFanTuningSupport = 1 << 22,
        ManualGfxTuningSupport = 1 << 23,
        ManualVramTuningSupport = 1 << 24,
        ManualPowerTuningSupport = 1 << 25,
        MotherboardIdentityRead = 1L << 26,
        BiosInfoRead = 1L << 27,
        PciExpressTopologyRead = 1L << 28,
        PciExpressLinkRead = 1L << 29,
        SuperIoSensorRead = 1L << 30,
        ChipsetInfoRead = 1L << 31,
        SuperIoIdentityRead = 1L << 32,
        EmbeddedControllerRead = 1L << 33,
        SuperIoProbeReport = 1L << 34
    }
}
