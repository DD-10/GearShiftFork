using GearShift.Models;
using GearShift.Services;

var root = Path.Combine(Path.GetTempPath(), "GearShift.ModeTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

try
{
    var portableMarker = Path.Combine(root, ".portable");
    var installedMarker = Path.Combine(root, ".installed");

    AssertPortable("la bandera --portable wins", AppMode.DetectIsPortable(root, new[] { "--portable" }));
    AssertInstalled("la bandera --installed wins", AppMode.DetectIsPortable(root, new[] { "--installed" }));

    File.WriteAllText(portableMarker, string.Empty);
    AssertPortable("el marcador .portable identifica la entrega portátil",
        AppMode.DetectIsPortable(root, Array.Empty<string>()));

    File.WriteAllText(installedMarker, string.Empty);
    AssertInstalled("el marcador .installed identifica la entrega instalada",
        AppMode.DetectIsPortable(root, Array.Empty<string>()));

    File.Delete(installedMarker);
    AssertPortable("una carpeta normal sin marcador es portátil",
        AppMode.DetectIsPortable(root, Array.Empty<string>()));

    var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    AssertInstalled("Program Files se reconoce como instalación heredada",
        AppMode.DetectIsPortable(programFiles, Array.Empty<string>()));

    Console.WriteLine("OK: detección de modo instalado/portátil validada.");

    // Curva de ventilador: se aplica tal cual se escribió, sin ningún mínimo global desde
    // 55 °C. La temperatura manda: los puntos nunca bajan al subir la temperatura.
    var userCurve = new List<GpuFanPoint>
    {
        new(40, 0),
        new(55, 0),
        new(85, 100)
    };
    var normalized = FanCurvePolicy.Normalize(userCurve, 0);
    AssertEqual("a 40 °C se usa la curva del usuario", 0, FanCurvePolicy.PercentAt(normalized, 40));
    AssertEqual("a 45 °C se usa la curva del usuario", 0, FanCurvePolicy.PercentAt(normalized, 45));
    AssertEqual("a 54 °C se usa la curva del usuario", 0, FanCurvePolicy.PercentAt(normalized, 54));

    var applied = FanCurvePolicy.Applied(userCurve, 0);
    AssertEqual("la curva aplicada mantiene el 0 % a 40 °C", 0, applied[0].FanPercent);
    AssertEqual("la curva aplicada mantiene el 0 % a 55 °C", 0, applied[1].FanPercent);

    var effective = FanCurvePolicy.EffectiveCurve(userCurve, 0, 30);
    AssertEqual("la curva efectiva respeta el punto de 40 °C", 0, effective[10].FanPercent);
    AssertEqual("la curva efectiva llega al 100 % a 83 °C", 100, effective[53].FanPercent);

    var falling = FanCurvePolicy.Normalize(new List<GpuFanPoint>
    {
        new(40, 60),
        new(60, 20)
    }, 0);
    AssertEqual("un punto que baja se corrige al aplicar", 60, falling[1].FanPercent);

    Console.WriteLine("OK: curva de ventilador validada (sin mínimo global, 100 % desde 83 °C).");

    // Guarda de arranque de GPU: marcador atómico, ventana de estabilidad e incidencias.
    var guardDir = Path.Combine(root, "gpu-guard");
    Directory.CreateDirectory(guardDir);

    var now = DateTimeOffset.UtcNow;
    using var guard = new GpuStartupGuard(guardDir,
        isSafeMode: () => false,
        now: () => now,
        stabilityWindow: TimeSpan.FromSeconds(2));

    // Sin marcador al inicio: no está bloqueado.
    if (guard.IsBlocked) throw new InvalidOperationException("Falló: no debería haber marcador al inicio.");
    if (guard.TryReadMarker(out var _)) throw new InvalidOperationException("Falló: no debería leerse ningún marcador.");

    // BeginApply escribe el marcador de forma duradera y deja el arranque bloqueado.
    if (!guard.BeginApply("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: BeginApply debería aceptar la aplicación.");
    if (!guard.IsBlocked) throw new InvalidOperationException("Falló: debería estar bloqueado tras BeginApply.");
    if (!guard.TryReadMarker(out var m) || m?.ProfileId != "perfil-1" || m?.GpuId != "GPU 1"
        || m?.DriverVersion != "531.79")
        throw new InvalidOperationException("Falló: el marcador debe contener perfil, GPU y controlador.");
    if (guard.BeginApply("perfil-2", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: BeginApply debe rechazarse mientras hay un marcador.");

    // La ventana de estabilidad limpia el marcador solo si transcurre sin incidentes.
    now = now.AddSeconds(3);
    // El temporizador del guarda usa el reloj real; forzar el tiempo no lo acelera,
    // así que esperamos la ventana real (2 s) en la prueba.
    System.Threading.Thread.Sleep(TimeSpan.FromSeconds(2.5));
    if (guard.IsBlocked)
        throw new InvalidOperationException("Falló: la ventana de estabilidad debería haber limpiado el marcador.");
    if (guard.Incidents != 0) throw new InvalidOperationException("Falló: las incidencias se reinician tras la ventana.");

    // Dos incidencias desactivan el arranque automático y se conservan entre sesiones.
    guard.RecordIncident();
    guard.RecordIncident();
    if (!guard.StartupDisabledByIncidents)
        throw new InvalidOperationException("Falló: dos incidencias deberían desactivar el arranque.");

    using var guard2 = new GpuStartupGuard(guardDir, isSafeMode: () => false, now: () => now);
    if (guard2.Incidents != 2)
        throw new InvalidOperationException("Falló: el contador de incidencias debe persistir.");

    // Modo seguro: no se escriben valores en la GPU y BeginApply se rechaza.
    using var safe = new GpuStartupGuard(guardDir, isSafeMode: () => true, now: () => now);
    if (!safe.IsSafeMode) throw new InvalidOperationException("Falló: modo seguro no detectado.");
    if (safe.BeginApply("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: BeginApply debe rechazarse en modo seguro.");

    // Reinicio manual del contador.
    guard2.ResetIncidents();
    if (guard2.Incidents != 0 || guard2.StartupDisabledByIncidents)
        throw new InvalidOperationException("Falló: ResetIncidents debe limpiar el contador.");

    Console.WriteLine("OK: guarda de arranque de GPU validado (marcador, estabilidad, incidencias, modo seguro).");
    return 0;
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}

static void AssertPortable(string scenario, bool actual)
{
    if (actual) return;
    throw new InvalidOperationException("Falló la prueba: " + scenario + "; se esperaba portátil.");
}

static void AssertInstalled(string scenario, bool actual)
{
    if (!actual) return;
    throw new InvalidOperationException("Falló la prueba: " + scenario + "; se esperaba instalado.");
}

static void AssertEqual(string scenario, int expected, int actual)
{
    if (expected == actual) return;
    throw new InvalidOperationException(
        $"Falló la prueba: {scenario}; se esperaba {expected} y se obtuvo {actual}.");
}
