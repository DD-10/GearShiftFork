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

    using (var guard3 = new GpuStartupGuard(guardDir, isSafeMode: () => false, now: () => now))
    {
        if (guard3.Incidents != 0)
            throw new InvalidOperationException("Falló: el contador reiniciado debe persistir en disco.");
    }

    Console.WriteLine("OK: guarda de arranque de GPU validado (marcador, estabilidad, incidencias, modo seguro).");

    // Escenario: cierre/fallo durante la ventana de estabilidad. El marcador debe persistir y
    // bloquear el siguiente arranque hasta que el usuario lo revalide.
    var crashDir = Path.Combine(root, "gpu-crash-window");
    Directory.CreateDirectory(crashDir);
    using (var crashGuard = new GpuStartupGuard(crashDir, isSafeMode: () => false,
        now: () => now, stabilityWindow: TimeSpan.FromMinutes(5)))
    {
        if (!crashGuard.BeginApply("perfil-crash", "GPU 1", "531.79"))
            throw new InvalidOperationException("Falló: BeginApply debería escribir el marcador.");
    }
    // Dispose equivale a un cierre del motor antes de completar la ventana: no borra el marcador.
    using (var rebooted = new GpuStartupGuard(crashDir, isSafeMode: () => false, now: () => now))
    {
        if (!rebooted.IsBlocked)
            throw new InvalidOperationException("Falló: un marcador pendiente debe persistir tras reiniciar el motor/equipo.");
        if (!rebooted.TryReadMarker(out var pending) || pending?.ProfileId != "perfil-crash")
            throw new InvalidOperationException("Falló: el marcador pendiente debe conservar el perfil.");
        if (rebooted.BeginApply("perfil-2", "GPU 1", "531.79"))
            throw new InvalidOperationException("Falló: BeginApply debe rechazarse con un marcador pendiente.");
        rebooted.ClearMarker();
    }

    // Escenario: incidencia dentro de la ventana de estabilidad. El marcador no se limpia.
    var incidentDir = Path.Combine(root, "gpu-incident-window");
    Directory.CreateDirectory(incidentDir);
    using (var incidentGuard = new GpuStartupGuard(incidentDir, isSafeMode: () => false,
        now: () => now, stabilityWindow: TimeSpan.FromSeconds(1)))
    {
        if (!incidentGuard.BeginApply("perfil-incidente", "GPU 1", "531.79"))
            throw new InvalidOperationException("Falló: BeginApply debería escribir el marcador.");
        incidentGuard.RecordIncident();
        Thread.Sleep(TimeSpan.FromMilliseconds(1300));
        if (!incidentGuard.IsBlocked)
            throw new InvalidOperationException("Falló: una incidencia durante la ventana no debe limpiar el marcador.");
        if (incidentGuard.Incidents != 1)
            throw new InvalidOperationException("Falló: la incidencia debe persistirse.");
        incidentGuard.ClearMarker();
    }

    // Escenario: marcador corrupto. Se detecta, bloquea la aplicación automática y se limpia.
    var corruptDir = Path.Combine(root, "gpu-corrupt-marker");
    Directory.CreateDirectory(corruptDir);
    File.WriteAllText(Path.Combine(corruptDir, "gpu-startup-pending.json"), "{json roto");
    using (var corruptGuard = new GpuStartupGuard(corruptDir, isSafeMode: () => false, now: () => now))
    {
        if (!corruptGuard.IsBlocked)
            throw new InvalidOperationException("Falló: un marcador corrupto debe considerarse bloqueo seguro.");
        if (!corruptGuard.MarkerCorrupt)
            throw new InvalidOperationException("Falló: debe exponerse que el marcador está corrupto.");
        if (corruptGuard.TryReadMarker(out _))
            throw new InvalidOperationException("Falló: un marcador corrupto no debe leerse como válido.");
        if (corruptGuard.BeginApply("perfil-x", "GPU 1", "531.79"))
            throw new InvalidOperationException("Falló: no debe aplicarse nada con un marcador corrupto.");
        corruptGuard.ClearMarker();
        if (corruptGuard.IsBlocked)
            throw new InvalidOperationException("Falló: ClearMarker debe limpiar también el marcador corrupto.");
    }

    // Escenario: bypass de modo seguro compartido entre UI y motor, limitado a la sesión actual.
    var bypassDir = Path.Combine(root, "gpu-bypass");
    Directory.CreateDirectory(bypassDir);
    var tokenA = "sesion-actual";
    var tokenB = "sesion-tras-reinicio";
    using var uiGuard = new GpuStartupGuard(bypassDir, isSafeMode: () => true, now: () => now,
        sessionToken: () => tokenA);
    using var engineGuard = new GpuStartupGuard(bypassDir, isSafeMode: () => true, now: () => now,
        sessionToken: () => tokenA);
    if (!engineGuard.IsSafeMode)
        throw new InvalidOperationException("Falló: el motor debe detectar modo seguro.");
    uiGuard.BypassSafeMode();
    if (engineGuard.IsSafeMode || !engineGuard.BypassSafeModeActive)
        throw new InvalidOperationException("Falló: el bypass debe ser visible para el motor en la misma sesión.");
    if (!engineGuard.BeginApply("perfil-bypass", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: con bypass activo debe permitirse BeginApply.");
    engineGuard.ClearMarker();
    using var nextBootGuard = new GpuStartupGuard(bypassDir, isSafeMode: () => true, now: () => now,
        sessionToken: () => tokenB);
    if (!nextBootGuard.IsSafeMode || nextBootGuard.BypassSafeModeActive)
        throw new InvalidOperationException("Falló: el bypass no debe sobrevivir a un reinicio de sesión.");

    // Escenario: sesión de perfil activo para detectar apagados/cierres inesperados.
    var activeDir = Path.Combine(root, "gpu-active-session");
    Directory.CreateDirectory(activeDir);
    using (var activeGuard = new GpuStartupGuard(activeDir, isSafeMode: () => false, now: () => now,
        sessionToken: () => tokenA))
    {
        if (!activeGuard.MarkProfileActive("perfil-activo", "GPU 1", "531.79"))
            throw new InvalidOperationException("Falló: debería guardarse la sesión activa.");
    }
    using (var reloaded = new GpuStartupGuard(activeDir, isSafeMode: () => false, now: () => now,
        sessionToken: () => tokenB))
    {
        if (!reloaded.TryReadActiveProfile(out var active) || active?.ProfileId != "perfil-activo"
            || active.SessionToken != tokenA || active.GpuId != "GPU 1")
            throw new InvalidOperationException("Falló: la sesión activa debe persistir con su token.");
        reloaded.ClearActiveProfile();
        if (reloaded.TryReadActiveProfile(out _))
            throw new InvalidOperationException("Falló: ClearActiveProfile debe limpiar la sesión activa.");
    }

    Console.WriteLine("OK: escenarios de fallo, corrupción, bypass y sesión activa validados.");

    // Validación de perfil de arranque: solo tras aplicar y superar la ventana sin incidencias.
    var validationDir = Path.Combine(root, "gpu-validation");
    Directory.CreateDirectory(validationDir);
    var validationNow = DateTimeOffset.UtcNow;
    var validation = new GpuProfileValidationStore(validationDir,
        now: () => validationNow, stabilityWindow: TimeSpan.FromSeconds(120));
    if (validation.IsValidated("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: sin aplicar no puede estar validado.");
    if (!validation.StartValidation("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: debería registrarse una validación pendiente.");
    if (!validation.HasPending || validation.IsValidated("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: la validación no debe completarse antes de la ventana.");
    if (validation.PromoteIfStable())
        throw new InvalidOperationException("Falló: PromoteIfStable no debe validar antes de tiempo.");
    validationNow = validationNow.AddSeconds(121);
    if (!validation.PromoteIfStable())
        throw new InvalidOperationException("Falló: PromoteIfStable debería validar tras la ventana.");
    if (validation.HasPending || !validation.IsValidated("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: el perfil debería quedar validado.");
    if (validation.IsValidated("perfil-1", "GPU 1", "550.00")
        || validation.IsValidated("perfil-1", "GPU 2", "531.79")
        || validation.IsValidated("perfil-2", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: la validación debe atarse a perfil, GPU y controlador.");

    var validationReloaded = new GpuProfileValidationStore(validationDir,
        now: () => validationNow, stabilityWindow: TimeSpan.FromSeconds(120));
    if (!validationReloaded.IsValidated("perfil-1", "GPU 1", "531.79"))
        throw new InvalidOperationException("Falló: la validación debe persistir entre sesiones.");

    if (!validation.StartValidation("perfil-1", "GPU 1", "550.00"))
        throw new InvalidOperationException("Falló: debería iniciarse la revalidación.");
    validation.CancelPending();
    validationNow = validationNow.AddSeconds(121);
    if (validation.PromoteIfStable() || validation.IsValidated("perfil-1", "GPU 1", "550.00"))
        throw new InvalidOperationException("Falló: una incidencia debe cancelar la validación pendiente.");

    Console.WriteLine("OK: validación de perfil de arranque (ventana, incidencias, hardware) validada.");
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
