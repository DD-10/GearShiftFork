using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using GearShift.Models;

namespace GearShift.Services;

// Telemetría de solo lectura para GPUs AMD / Intel cuando no hay NVIDIA NVAPI.
// Usa DXGI para nombre y VRAM real (>4 GB), WMI para driver y contadores de Windows para carga/VRAM en uso.
internal static class NonNvidiaGpuTelemetry
{
    private const uint VendorMicrosoft = 0x1414;
    private static readonly Guid IidDxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");

    private static string _cachedName = "";
    private static string _cachedDriver = "";
    private static int _cachedVramTotalMb;
    private static long? _cachedAdapterLuid;
    private static bool _adapterProbed;

    private static readonly object CounterLock = new();
    private static PerformanceCounter[]? _engineCounters;
    private static PerformanceCounter[]? _vramCounters;
    private static DateTime _lastCounterRefresh = DateTime.MinValue;
    private static readonly Regex InstanceLuidPattern = new(
        @"(?:^|_)luid_0x(?<high>[0-9a-f]{8})_0x(?<low>[0-9a-f]{8})(?=_|$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Devuelve la versión del controlador de vídeo desde WMI, con caché.</summary>
    internal static string ReadDriverVersion()
    {
        if (!string.IsNullOrWhiteSpace(_cachedDriver)) return _cachedDriver;
        EnsureAdapterMetadata();
        return _cachedDriver;
    }

    public static GpuSnapshot Read()
    {
        EnsureAdapterMetadata();
        if (string.IsNullOrWhiteSpace(_cachedName))
            return new GpuSnapshot { IsAvailable = false, SupportsControl = false };

        var (loadPct, vramUsedMb) = ReadLiveCounters(_cachedAdapterLuid);
        return CreateSnapshot(_cachedName, _cachedDriver, _cachedVramTotalMb, loadPct, vramUsedMb);
    }

    internal static GpuSnapshot CreateSnapshot(
        string name,
        string driverVersion,
        int vramTotalMb,
        int? loadPercent,
        int? vramUsedMb)
    {
        var fanText = LocalizationService.CurrentLanguage == "en" ? "Read-only" : "Solo lectura";
        var countersAvailable = loadPercent.HasValue && vramUsedMb.HasValue;

        return new GpuSnapshot
        {
            IsAvailable = true,
            SupportsControl = false,
            Name = name,
            DriverVersion = driverVersion,
            GpuLoadPercent = loadPercent.GetValueOrDefault(),
            HasGpuLoadData = loadPercent.HasValue,
            VramUsedMb = vramUsedMb.GetValueOrDefault(),
            HasVramData = vramUsedMb.HasValue,
            VramTotalMb = vramTotalMb,
            FanMode = fanText,
            FanIsManual = false,
            LastError = countersAvailable
                ? ""
                : LocalizationService.Tr("No se pudo asociar la telemetría de carga y VRAM de Windows con certeza a esta GPU.")
        };
    }

    private static void EnsureAdapterMetadata()
    {
        if (_adapterProbed) return;
        _adapterProbed = true;

        try
        {
            if (TryReadDxgiAdapter(out var dxgiName, out var vramMb, out var adapterLuid))
            {
                _cachedName = dxgiName;
                _cachedVramTotalMb = vramMb;
                _cachedAdapterLuid = adapterLuid;
            }
        }
        catch { }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DriverVersion, AdapterRAM FROM Win32_VideoController");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = (obj["Name"]?.ToString() ?? "").Trim();
                if (string.IsNullOrEmpty(name) ||
                    name.Contains("Microsoft Basic", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.IsNullOrEmpty(_cachedName))
                    _cachedName = name;

                if (string.IsNullOrEmpty(_cachedDriver))
                    _cachedDriver = (obj["DriverVersion"]?.ToString() ?? "").Trim();

                if (_cachedVramTotalMb <= 0 && obj["AdapterRAM"] is uint ramBytes && ramBytes > 0)
                    _cachedVramTotalMb = (int)(ramBytes / (1024 * 1024));

                if (!string.IsNullOrEmpty(_cachedName) && !string.IsNullOrEmpty(_cachedDriver))
                    break;
            }
        }
        catch { }
    }

    internal static IReadOnlyList<string> FilterInstancesForAdapter(IEnumerable<string> instanceNames, long? adapterLuid)
    {
        if (adapterLuid is null) return Array.Empty<string>();

        return instanceNames
            .Where(name => TryGetInstanceLuid(name, out var instanceLuid) && instanceLuid == adapterLuid.Value)
            .ToArray();
    }

    private static bool TryGetInstanceLuid(string instanceName, out long adapterLuid)
    {
        adapterLuid = 0;
        var match = InstanceLuidPattern.Match(instanceName);
        if (!match.Success ||
            !uint.TryParse(match.Groups["high"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var high) ||
            !uint.TryParse(match.Groups["low"].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var low))
            return false;

        adapterLuid = unchecked((long)(((ulong)high << 32) | low));
        return true;
    }

    private static (int? LoadPercent, int? VramUsedMb) ReadLiveCounters(long? adapterLuid)
    {
        lock (CounterLock)
        {
            try
            {
                if (_engineCounters is null || (DateTime.UtcNow - _lastCounterRefresh).TotalSeconds > 30)
                {
                    DisposeCounters();
                    _lastCounterRefresh = DateTime.UtcNow;

                    _engineCounters = CreateCounters("GPU Engine", "Utilization Percentage", adapterLuid,
                        n => n.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase) ||
                             n.Contains("engtype_Compute", StringComparison.OrdinalIgnoreCase));
                    foreach (var counter in _engineCounters)
                    {
                        try { _ = counter.NextValue(); } catch { }
                    }
                    _vramCounters = CreateCounters("GPU Adapter Memory", "Dedicated Usage", adapterLuid);
                }

                double load = 0;
                var loadRead = _engineCounters is { Length: > 0 };
                foreach (var counter in _engineCounters ?? Array.Empty<PerformanceCounter>())
                {
                    try
                    {
                        var value = counter.NextValue();
                        if (!float.IsFinite(value) || value < 0) loadRead = false;
                        else load += value;
                    }
                    catch { loadRead = false; }
                }

                long vramBytes = 0;
                var vramRead = _vramCounters is { Length: > 0 };
                foreach (var counter in _vramCounters ?? Array.Empty<PerformanceCounter>())
                {
                    try
                    {
                        var value = counter.NextValue();
                        if (!float.IsFinite(value) || value < 0 || value > long.MaxValue)
                        {
                            vramRead = false;
                            continue;
                        }

                        var bytes = (long)value;
                        if (bytes > vramBytes) vramBytes = bytes;
                    }
                    catch { vramRead = false; }
                }

                var loadPercent = loadRead && double.IsFinite(load)
                    ? (int)Math.Round(Math.Clamp(load, 0, 100))
                    : (int?)null;
                int? vramUsedMb = vramRead
                    ? (int)Math.Clamp(vramBytes / (1024 * 1024), 0, int.MaxValue)
                    : null;
                return (loadPercent, vramUsedMb);
            }
            catch
            {
                return (null, null);
            }
        }
    }

    private static PerformanceCounter[] CreateCounters(
        string categoryName,
        string counterName,
        long? adapterLuid,
        Func<string, bool>? instanceFilter = null)
    {
        var counters = new List<PerformanceCounter>();
        try
        {
            if (!PerformanceCounterCategory.Exists(categoryName))
                return Array.Empty<PerformanceCounter>();

            var names = FilterInstancesForAdapter(
                new PerformanceCounterCategory(categoryName).GetInstanceNames(), adapterLuid);
            if (instanceFilter is not null)
                names = names.Where(instanceFilter).ToArray();

            foreach (var name in names)
                counters.Add(new PerformanceCounter(categoryName, counterName, name, true));

            return counters.ToArray();
        }
        catch
        {
            foreach (var counter in counters)
                counter.Dispose();
            return Array.Empty<PerformanceCounter>();
        }
    }

    private static void DisposeCounters()
    {
        if (_engineCounters is not null)
        {
            foreach (var c in _engineCounters) c.Dispose();
            _engineCounters = null;
        }
        if (_vramCounters is not null)
        {
            foreach (var c in _vramCounters) c.Dispose();
            _vramCounters = null;
        }
    }

    private static bool TryReadDxgiAdapter(out string name, out int vramTotalMb, out long adapterLuid)
    {
        name = "";
        vramTotalMb = 0;
        adapterLuid = 0;

        var guid = IidDxgiFactory1;
        if (CreateDXGIFactory1(ref guid, out var factoryPtr) != 0 || factoryPtr == IntPtr.Zero)
            return false;

        try
        {
            var factory = (IDXGIFactory1)Marshal.GetObjectForIUnknown(factoryPtr);
            try
            {
                for (uint i = 0; factory.EnumAdapters1(i, out var adapter) == 0; i++)
                {
                    try
                    {
                        if (adapter.GetDesc1(out var desc) == 0 && desc.VendorId != VendorMicrosoft)
                        {
                            var mb = (int)(desc.DedicatedVideoMemory.ToUInt64() / (1024UL * 1024UL));
                            if (mb >= vramTotalMb)
                            {
                                name = (desc.Description ?? "").TrimEnd('\0', ' ');
                                vramTotalMb = mb;
                                adapterLuid = desc.AdapterLuid;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(adapter);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        finally
        {
            Marshal.Release(factoryPtr);
        }

        return !string.IsNullOrEmpty(name);
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
        [PreserveSig] int EnumAdapters(uint Adapter, out IntPtr ppAdapter);
        [PreserveSig] int MakeWindowAssociation(IntPtr WindowHandle, uint Flags);
        [PreserveSig] int GetWindowAssociation(out IntPtr pWindowHandle);
        [PreserveSig] int CreateSwapChain(IntPtr pDevice, IntPtr pDesc, out IntPtr ppSwapChain);
        [PreserveSig] int CreateSoftwareAdapter(IntPtr Module, out IntPtr ppAdapter);
        [PreserveSig] int EnumAdapters1(uint Adapter, out IDXGIAdapter1 ppAdapter);
        [PreserveSig] [return: MarshalAs(UnmanagedType.Bool)] bool IsCurrent();
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
        [PreserveSig] int EnumOutputs(uint Output, out IntPtr ppOutput);
        [PreserveSig] int GetDesc(IntPtr pDesc);
        [PreserveSig] int CheckInterfaceSupport(ref Guid InterfaceName, out long pUMDVersion);
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 pDesc);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public UIntPtr DedicatedVideoMemory;
        public UIntPtr DedicatedSystemMemory;
        public UIntPtr SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }
}
