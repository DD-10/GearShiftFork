using System;
using System.IO;
using System.Text.Json;

namespace GearShift.Services;

/// <summary>
/// Valida perfiles de GPU para el arranque: solo se consideran válidos tras aplicarse y
/// superar la ventana de estabilidad sin incidencias, y quedan ligados a la GPU y al
/// controlador actuales. Editar o reemplazar el perfil exige revalidarlo.
/// </summary>
public sealed class GpuProfileValidationStore
{
    private const int DefaultWindowSeconds = 120;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _pendingPath;
    private readonly string _validatedPath;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<long> _awakeMs;
    private readonly TimeSpan _window;
    private readonly Func<string> _sessionToken;
    private readonly object _sync = new();

    public GpuProfileValidationStore(string directory, Func<DateTimeOffset>? now = null,
        TimeSpan? stabilityWindow = null, Func<string>? sessionToken = null, Func<long>? awakeMs = null)
    {
        _pendingPath = Path.Combine(directory, "gpu-profile-validation-pending.json");
        _validatedPath = Path.Combine(directory, "gpu-profile-validation.json");
        _now = now ?? (() => DateTimeOffset.UtcNow);
        // No avanza en suspensión ni al cambiar la hora de Windows (desde .NET 11).
        _awakeMs = awakeMs ?? (() => Environment.TickCount64);
        _window = stabilityWindow ?? TimeSpan.FromSeconds(DefaultWindowSeconds);
        _sessionToken = sessionToken ?? GpuStartupGuard.DefaultSessionToken;
    }

    public bool HasPending
    {
        get { lock (_sync) return File.Exists(_pendingPath); }
    }

    /// <summary>Registra una aplicación reciente que debe superar la ventana sin incidencias.</summary>
    public bool StartValidation(string profileId, string gpuId, string driverVersion, string fingerprint = "")
    {
        if (string.IsNullOrWhiteSpace(profileId)) return false;
        lock (_sync)
        {
            var record = new ValidationRecord
            {
                ProfileId = profileId,
                GpuId = gpuId,
                DriverVersion = driverVersion,
                Fingerprint = fingerprint,
                TimestampUtc = _now(),
                AwakeMs = _awakeMs(),
                SessionToken = _sessionToken()
            };
            return DurableIo.WriteAllTextAtomic(_pendingPath,
                JsonSerializer.Serialize(record, JsonOptions), out _);
        }
    }

    /// <summary>Convierte la validación pendiente en validada si ya pasó la ventana.</summary>
    public bool PromoteIfStable()
    {
        lock (_sync)
        {
            var pending = Read(_pendingPath);
            if (pending is null) return false;
            // Una validación de otro arranque no superó la ventana: el equipo se reinició antes.
            if (!string.Equals(pending.SessionToken, _sessionToken(), StringComparison.Ordinal))
            {
                DurableIo.DeleteIfExists(_pendingPath, out _);
                return false;
            }
            if (pending.AwakeMs is not { } since || _awakeMs() - since < _window.TotalMilliseconds) return false;

            // Una validación por perfil: probar otro no invalida el que se aplica al arrancar.
            var validated = ReadValidated();
            validated.RemoveAll(r => string.Equals(r.ProfileId, pending.ProfileId, StringComparison.Ordinal));
            validated.Add(new ValidationRecord
            {
                ProfileId = pending.ProfileId,
                GpuId = pending.GpuId,
                DriverVersion = pending.DriverVersion,
                Fingerprint = pending.Fingerprint,
                TimestampUtc = _now()
            });
            if (!SaveValidated(validated)) return false;
            DurableIo.DeleteIfExists(_pendingPath, out _);
            return true;
        }
    }

    /// <summary>
    /// True si el perfil sobrevivió la ventana en esta misma GPU y controlador. Una versión de
    /// controlador vacía (Windows no pudo leerla) no se considera un cambio.
    /// </summary>
    public bool IsValidated(string profileId, string gpuId, string driverVersion, string fingerprint = "")
    {
        lock (_sync)
        {
            var record = ReadValidated().FirstOrDefault(r =>
                string.Equals(r.ProfileId, profileId, StringComparison.Ordinal));
            return record is not null
                && string.Equals(record.GpuId, gpuId, StringComparison.Ordinal)
                && (string.IsNullOrEmpty(record.DriverVersion) || string.IsNullOrEmpty(driverVersion)
                    || string.Equals(record.DriverVersion, driverVersion, StringComparison.Ordinal))
                && string.Equals(record.Fingerprint, fingerprint, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Retira la validación de un perfil que falló. Una posterior a <paramref name="failedAt"/> se
    /// conserva: el usuario ya lo volvió a probar después de ese fallo.
    /// </summary>
    public void Revoke(string profileId, DateTimeOffset failedAt)
    {
        lock (_sync)
        {
            var validated = ReadValidated();
            if (validated.RemoveAll(r => r.TimestampUtc <= failedAt
                && string.Equals(r.ProfileId, profileId, StringComparison.Ordinal)) > 0)
                SaveValidated(validated);
        }
    }

    /// <summary>Cancela la validación pendiente (por ejemplo, si hubo una incidencia).</summary>
    public bool CancelPending()
    {
        lock (_sync) return DurableIo.DeleteIfExists(_pendingPath, out _);
    }

    /// <summary>Descarta validación pendiente y validada (por ejemplo, al cambiar de GPU).</summary>
    public void Invalidate()
    {
        lock (_sync)
        {
            DurableIo.DeleteIfExists(_pendingPath, out _);
            DurableIo.DeleteIfExists(_validatedPath, out _);
        }
    }

    private bool SaveValidated(List<ValidationRecord> records)
        => DurableIo.WriteAllTextAtomic(_validatedPath, JsonSerializer.Serialize(records, JsonOptions), out _);

    /// <summary>Admite el formato anterior, que guardaba un solo perfil.</summary>
    private List<ValidationRecord> ReadValidated()
    {
        try
        {
            if (!File.Exists(_validatedPath)) return new();
            var json = DurableIo.ReadAllTextShared(_validatedPath);
            if (!json.TrimStart().StartsWith('['))
                return Read(_validatedPath) is { } single ? new() { single } : new();
            return (JsonSerializer.Deserialize<List<ValidationRecord?>>(json, JsonOptions) ?? new())
                .OfType<ValidationRecord>()
                .Where(r => !string.IsNullOrWhiteSpace(r.ProfileId))
                .ToList();
        }
        catch { return new(); }
    }

    private static ValidationRecord? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var record = JsonSerializer.Deserialize<ValidationRecord>(DurableIo.ReadAllTextShared(path), JsonOptions);
            return string.IsNullOrWhiteSpace(record?.ProfileId) ? null : record;
        }
        catch { return null; }
    }

    private sealed class ValidationRecord
    {
        public string ProfileId { get; set; } = "";
        public string GpuId { get; set; } = "";
        public string DriverVersion { get; set; } = "";
        public string Fingerprint { get; set; } = "";
        public DateTimeOffset TimestampUtc { get; set; }
        public long? AwakeMs { get; set; }
        public string SessionToken { get; set; } = "";
    }
}
