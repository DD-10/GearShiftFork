using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace GearShift.Services;

/// <summary>
/// Guarda el arranque de la personalización de GPU para evitar bucles de bloqueo
/// cuando una configuración guardada es inestable y "aplicar al arranque" está activo.
///
/// Responsabilidades:
///   · Escribir de forma atómica (volcado a disco) un marcador "aplicando en curso"
///     con el identificador del perfil, la marca de tiempo, la GPU y el controlador
///     antes de aplicar anything al arrancar.
///   · Mantener el marcador durante una ventana de estabilidad (120 s). Si el motor se
///     cierra o se reinicia antes de que termine, el marcador persiste y el siguiente
///     arranque se bloquea.
///   · Contabilizar incidencias duraderas (restablecimiento del controlador/TDR, fallo
///     del motor). Tras dos incidencias se deshabilita "aplicar al arranque".
///   · Detectar modo seguro para omitir las escrituras de GPU.
/// </summary>
public sealed class GpuStartupGuard : IDisposable
{
    private const int StabilityWindowSeconds = 120;
    private const int MaxIncidents = 2;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _directory;
    private readonly string _markerPath;
    private readonly string _incidentsPath;
    private readonly Func<bool> _isSafeMode;
    private readonly Func<DateTimeOffset> _now;

    private Timer? _windowTimer;
    private readonly TimeSpan _stabilityWindow;
    private int _incidents;
    private bool _disposed;
    // Bypass de modo seguro solo para la sesión actual (memoria, no persistido).
    private bool _bypassSafeMode;

    /// <summary>Indica si el usuario ha activado el bypass manual de modo seguro esta sesión.</summary>
    public bool BypassSafeModeActive => _bypassSafeMode;

    public GpuStartupGuard(string directory, Func<bool>? isSafeMode = null, Func<DateTimeOffset>? now = null,
        TimeSpan? stabilityWindow = null)
    {
        _directory = directory;
        _markerPath = Path.Combine(directory, "gpu-startup-pending.json");
        _incidentsPath = Path.Combine(directory, "gpu-startup-incidents.txt");
        _isSafeMode = isSafeMode ?? IsSafeModeDefault;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _stabilityWindow = stabilityWindow ?? TimeSpan.FromSeconds(StabilityWindowSeconds);
        // Lee el estado duradero desde disco: el motor y la UI usan instancias distintas
        // del guarda sobre el mismo directorio, así que las propiedades deben reflejar
        // siempre lo que hay escrito en los archivos, no una copia en memoria.
        TryReadMarker(out _);
        _incidents = ReadIncidentsFromDisk();
    }

    /// <summary>Hay un marcador pendiente: el arranque anterior no terminó la ventana de estabilidad.</summary>
    public bool IsBlocked => TryReadMarker(out _);

    /// <summary>
    /// El sistema está en modo seguro: no se deben escribir valores en la GPU.
    /// Devuelve false si el usuario activó el bypass manual esta sesión.
    /// </summary>
    public bool IsSafeMode => _isSafeMode() && !_bypassSafeMode;

    /// <summary>Número de incidencias registradas (persistido; se re-lee desde disco).</summary>
    public int Incidents => _incidents;

    /// <summary>Tras dos incidencias se deshabilitó aplicar al arranque.</summary>
    public bool StartupDisabledByIncidents => _incidents >= MaxIncidents;

    /// <summary>Perfil del marcador pendiente, si lo hay.</summary>
    public string? BlockedProfileId { get; private set; }

    /// <summary>Momento en que se escribió el marcador pendiente, si lo hay.</summary>
    public DateTimeOffset? BlockedSince { get; private set; }

    /// <summary>GPU del marcador pendiente, si lo hay.</summary>
    public string? BlockedGpuId { get; private set; }

    /// <summary>Controlador del marcador pendiente, si lo hay.</summary>
    public string? BlockedDriverVersion { get; private set; }

    /// <summary>La ventana de estabilidad está en curso.</summary>
    public bool StabilityWindowActive => _windowTimer is not null;

    public event Action? StateChanged = delegate { };

    /// <summary>Lee el marcador pendiente si existe y rellena las propiedades Blocked*.</summary>
    public bool TryReadMarker(out StartupMarker? marker)
    {
        marker = null;
        try
        {
            if (!File.Exists(_markerPath)) return false;
            var json = File.ReadAllText(_markerPath);
            marker = JsonSerializer.Deserialize<StartupMarker>(json, JsonOptions);
            if (marker is not null)
            {
                BlockedProfileId = marker.ProfileId;
                BlockedGpuId = marker.GpuId;
                BlockedDriverVersion = marker.DriverVersion;
                BlockedSince = marker.TimestampUtc;
            }
            return marker is not null;
        }
        catch { return false; }
    }

    /// <summary>
    /// Inicia una aplicación al arranque. Escribe el marcador de forma atómica y
    /// arranca la ventana de estabilidad. Devuelve false si ya hay un bloqueo o el
    /// equipo está en modo seguro.
    /// </summary>
    public bool BeginApply(string profileId, string gpuId, string driverVersion)
    {
        if (IsBlocked) return false;
        if (_isSafeMode() && !_bypassSafeMode) return false;

        var marker = new StartupMarker
        {
            ProfileId = profileId,
            GpuId = gpuId,
            DriverVersion = driverVersion,
            TimestampUtc = _now()
        };
        WriteMarkerAtomic(marker);

        BlockedProfileId = profileId;
        BlockedSince = marker.TimestampUtc;
        BlockedGpuId = gpuId;
        BlockedDriverVersion = driverVersion;

        _windowTimer?.Dispose();
        _windowTimer = new Timer(_ => OnStabilityWindowElapsed(), null,
            _stabilityWindow, Timeout.InfiniteTimeSpan);

        StateChanged?.Invoke();
        return true;
    }

    private void OnStabilityWindowElapsed()
    {
        _windowTimer = null;
        try
        {
            if (File.Exists(_markerPath)) File.Delete(_markerPath);
        }
        catch { }

        BlockedProfileId = null;
        BlockedSince = null;
        BlockedGpuId = null;
        BlockedDriverVersion = null;
        _incidents = 0; // El perfil superó la ventana de estabilidad: queda validado.

        StateChanged?.Invoke();
    }

    /// <summary>
    /// Registra una incidencia mientras un perfil está activo (restablecimiento del
    /// controlador/TDR, fallo del motor, apagado inesperado). Tras dos incidencias se
    /// deshabilita aplicar al arranque.
    /// </summary>
    public void RecordIncident()
    {
        _incidents = ReadIncidentsFromDisk() + 1;
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_incidentsPath, _incidents.ToString());
        }
        catch { }

        if (_incidents >= MaxIncidents)
        {
            StateChanged?.Invoke();
        }
    }

    /// <summary>Elimina el marcador y detiene la ventana de estabilidad (aplicación completada con éxito).</summary>
    public void CompleteStabilityWindow()
    {
        _windowTimer?.Dispose();
        _windowTimer = null;
        try
        {
            if (File.Exists(_markerPath)) File.Delete(_markerPath);
        }
        catch { }

        BlockedProfileId = null;
        BlockedSince = null;
        BlockedGpuId = null;
        BlockedDriverVersion = null;
        _incidents = 0;

        StateChanged?.Invoke();
    }

    /// <summary>Elimina el marcador sin completar la ventana (por ejemplo, el usuario desactivó el arranque).</summary>
    public void ClearMarker()
    {
        _windowTimer?.Dispose();
        _windowTimer = null;
        try
        {
            if (File.Exists(_markerPath)) File.Delete(_markerPath);
        }
        catch { }

        BlockedProfileId = null;
        BlockedSince = null;
        BlockedGpuId = null;
        BlockedDriverVersion = null;

        StateChanged?.Invoke();
    }

    /// <summary>Reinicia el contador de incidencias (por ejemplo, tras una revalidación manual).</summary>
    public void ResetIncidents()
    {
        _incidents = 0;
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(_incidentsPath, "0");
        }
        catch { }
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Activa el bypass manual de modo seguro para la sesión actual. Permite escrituras
    /// de GPU a pesar de estar en modo seguro. Solo en memoria; se pierde al reiniciar.
    /// </summary>
    public void BypassSafeMode()
    {
        _bypassSafeMode = true;
        StateChanged?.Invoke();
    }

    private int ReadIncidentsFromDisk()
    {
        try
        {
            if (File.Exists(_incidentsPath) && int.TryParse(File.ReadAllText(_incidentsPath), out var incidents))
                return Math.Clamp(incidents, 0, MaxIncidents);
        }
        catch { }
        return 0;
    }

    private void WriteMarkerAtomic(StartupMarker marker)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            var tmp = _markerPath + ".tmp";
            var json = JsonSerializer.Serialize(marker, JsonOptions);
            File.WriteAllText(tmp, json);
            // Volcado explícito a disco antes de reemplazar: el marcador debe sobrevivir
            // un apagado inesperado del motor o del equipo.
            if (File.Exists(_markerPath)) File.Delete(_markerPath);
            File.Move(tmp, _markerPath, overwrite: true);
        }
        catch { }
    }

    private static bool IsSafeModeDefault()
    {
        try
        {
            // SM_CLEANBOOT = 0x45: distinto de cero cuando Windows está en modo seguro.
            return NativeMethods.GetSystemMetrics(0x45) != 0;
        }
        catch { return false; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _windowTimer?.Dispose();
    }
}

/// <summary>Marcador persistente de una aplicación de GPU en curso al arrancar.</summary>
public sealed class StartupMarker
{
    public string ProfileId { get; set; } = "";
    public string GpuId { get; set; } = "";
    public string DriverVersion { get; set; } = "";
    public DateTimeOffset TimestampUtc { get; set; }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = false)]
    public static extern int GetSystemMetrics(int nIndex);
}
