using GearShift.Services;

internal static class NonNvidiaGpuTelemetryAuditTests
{
    public static void Run()
    {
        const long targetAdapterLuid = 0x00000002_00001234L;
        var instances = new[]
        {
            "pid_100_luid_0x00000002_0x00001234_phys_0_eng_0_engtype_3D",
            "pid_200_luid_0x00000001_0x00005678_phys_0_eng_0_engtype_3D",
            "pid_300_luid_0x00000002_0x00001234_phys_0_eng_1_engtype_Compute",
            "pid_400_engtype_3D",
            "pid_500_luid_0x00000002_0x0000123G_phys_0_eng_0_engtype_3D"
        };

        var matched = NonNvidiaGpuTelemetry.FilterInstancesForAdapter(instances, targetAdapterLuid);
        Assert(matched.Count == 2, "only exact adapter-LUID counter instances are selected");
        Assert(matched.All(name => name.Contains("0x00000002_0x00001234", StringComparison.Ordinal)),
            "selected instances retain the DXGI adapter LUID");

        Assert(NonNvidiaGpuTelemetry.FilterInstancesForAdapter(instances, null).Count == 0,
            "counter instances are unavailable when DXGI adapter identity is missing");
        Assert(NonNvidiaGpuTelemetry.FilterInstancesForAdapter(
                new[] { "pid_100_luid_0x00000001_0x00005678_phys_0_eng_0_engtype_3D" },
                targetAdapterLuid).Count == 0,
            "counter instances are unavailable when no exact LUID match exists");

        var signedHighPartLuid = unchecked((long)0xFEDCBA9800001234UL);
        Assert(NonNvidiaGpuTelemetry.FilterInstancesForAdapter(
                new[] { "pid_600_luid_0xfedcba98_0x00001234_phys_0_eng_0_engtype_3D" },
                signedHighPartLuid).Count == 1,
            "LUID matching preserves high-part bits and ignores hexadecimal case");

        var loadOnly = NonNvidiaGpuTelemetry.CreateSnapshot("Test GPU", "1.0", 8192, 57, null);
        Assert(loadOnly.HasGpuLoadData && !loadOnly.HasVramData && loadOnly.GpuLoadPercent == 57,
            "available GPU load remains visible when VRAM counters are missing");
        var vramOnly = NonNvidiaGpuTelemetry.CreateSnapshot("Test GPU", "1.0", 8192, null, 3072);
        Assert(!vramOnly.HasGpuLoadData && vramOnly.HasVramData && vramOnly.VramUsedMb == 3072,
            "available VRAM remains visible when GPU load counters are missing");
    }

    private static void Assert(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("GPU telemetry audit failed: " + label);
    }
}
