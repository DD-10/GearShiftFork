using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using GearShift.Models;
using GearShift.Services;
using Microsoft.Win32;

// Pruebas de integración, estabilidad, restauración y rendimiento
var tempDir = Path.Combine(Path.GetTempPath(), "GearShift.AuditTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempDir);
var regSubKey = @"Software\GearShiftAuditTest-" + Guid.NewGuid().ToString("N");
var sysInfo = new SystemInfoService();

try
{
    // 1. Persistencia entre cierres, no sobrescritura de respaldos y restauración exacta
    RegistryHelper.SetValue(RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword", 42, RegistryValueKind.DWord);
    RegistryHelper.SetValue(RegistryHive.CurrentUser, "64", regSubKey, "MultiVal", new[] { "a", "b" }, RegistryValueKind.MultiString);

    var b1 = new BackupService(tempDir);
    var ts1 = new TweakService(b1, sysInfo);

    var t1 = new Tweak
    {
        Id = "test.tweak1",
        Name = "Test Tweak 1",
        Description = "Test",
        Category = TweakCategory.Sistema,
        Reversible = true,
        RequiredRestoreEntries = 2,
        Detect = _ => RegistryHelper.GetValue(RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword") is int v && v == 999,
        Apply = ctx =>
        {
            ctx.Backup.BackupRegistryValue("test.tweak1", RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword");
            ctx.Backup.BackupRegistryValue("test.tweak1", RegistryHive.CurrentUser, "64", regSubKey, "NewValue");
            RegistryHelper.SetValue(RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword", 999, RegistryValueKind.DWord);
            RegistryHelper.SetValue(RegistryHive.CurrentUser, "64", regSubKey, "NewValue", "temp", RegistryValueKind.String);
            return new TweakResult(true, "OK");
        }
    };

    var t2 = new Tweak
    {
        Id = "test.tweak2",
        Name = "Test Tweak 2",
        Description = "Test",
        Category = TweakCategory.Sistema,
        Reversible = true,
        RequiredRestoreEntries = 1,
        Detect = _ => RegistryHelper.GetValue(RegistryHive.CurrentUser, "64", regSubKey, "Tweak2Val") is int v && v == 1,
        Apply = ctx =>
        {
            ctx.Backup.BackupRegistryValue("test.tweak2", RegistryHive.CurrentUser, "64", regSubKey, "Tweak2Val");
            RegistryHelper.SetValue(RegistryHive.CurrentUser, "64", regSubKey, "Tweak2Val", 1, RegistryValueKind.DWord);
            return new TweakResult(true, "OK");
        }
    };

    Assert(ts1.Apply(t1).Success, "Aplicar t1");
    Assert(ts1.Apply(t2).Success, "Aplicar t2");

    // Verificar que un segundo BackupRegistryValue NO sobrescribe el respaldo original (42)
    Assert(b1.BackupRegistryValue("test.tweak1", RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword"), "Segunda llamada BackupRegistryValue");

    // Simular cierre y reapertura de GearShift (nueva instancia desde disco)
    var b2 = new BackupService(tempDir);
    var ts2 = new TweakService(b2, sysInfo);
    ts2.LoadSavedStates(new[] { t1, t2 });
    Assert(t1.IsApplied && t1.HasRestoreData, "Estado y respaldo t1 persisten tras reabrir");
    Assert(t2.IsApplied && t2.HasRestoreData, "Estado y respaldo t2 persisten tras reabrir");

    // Restauración individual de t1
    Assert(ts2.Revert(t1).Success, "Revert individual t1");
    Assert(RegistryHelper.GetValue(RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword") is int d && d == 42, "ExistingDword restaurado a 42 sin sobrescritura");
    Assert(!RegistryHelper.Exists(RegistryHive.CurrentUser, "64", regSubKey, "NewValue"), "NewValue eliminado tras restaurar");
    Assert(t2.IsApplied, "t2 sigue aplicado tras revertir t1");

    // RevertAllAvailable para el restante (t2) + un tweak no reversible
    var tNonRev = new Tweak { Id = "test.nonrev", Name = "NonRev", Description = "Test", Category = TweakCategory.Sistema, Reversible = false };
    b2.BackupRegistryValue("test.nonrev", RegistryHive.CurrentUser, "64", regSubKey, "MultiVal");
    var revAll = ts2.RevertAllAvailable(new[] { t1, t2, tNonRev });
    Assert(revAll.Restored == 1 && revAll.Failed == 0 && revAll.Unavailable == 1, $"RevertAllAvailable exacto (got {revAll})");
    Assert(!RegistryHelper.Exists(RegistryHive.CurrentUser, "64", regSubKey, "Tweak2Val"), "Tweak2Val eliminado tras RevertAllAvailable");

    // 2. Simulación de error de permisos / escritura y fallo a mitad de lote
    var lockedDir = Path.Combine(tempDir, "locked");
    Directory.CreateDirectory(lockedDir);
    var bLocked = new BackupService(lockedDir);
    // Hacer state.json solo lectura para simular error de acceso al guardar respaldo
    bLocked.BackupRegistryValue("seed", RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword");
    var stateFile = Path.Combine(lockedDir, "state.json");
    File.SetAttributes(stateFile, FileAttributes.ReadOnly);
    var saveFailedGracefully = !bLocked.BackupRegistryValue("fail.save", RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword");
    File.SetAttributes(stateFile, FileAttributes.Normal);
    Assert(saveFailedGracefully, "BackupService revierte en memoria si falla escritura en disco");
    Assert(!bLocked.HasRestoreData("fail.save"), "No queda respaldo corrupto tras fallo de guardado");

    // Simulación de interrupción a mitad de ejecución: Apply que lanza excepción tras respaldar
    var tThrow = new Tweak
    {
        Id = "test.throw",
        Name = "Throw Tweak",
        Description = "Test",
        Category = TweakCategory.Sistema,
        Reversible = true,
        Apply = ctx =>
        {
            ctx.Backup.BackupRegistryValue("test.throw", RegistryHive.CurrentUser, "64", regSubKey, "ExistingDword");
            throw new IOException("Interrupción simulada");
        }
    };
    var throwRes = ts2.Apply(tThrow);
    Assert(!throwRes.Success && throwRes.Message.Contains("Interrupción"), "Excepción en Apply capturada sin tumbar la app");
    Assert(b2.HasRestoreData("test.throw"), "Respaldo previo conservado tras interrupción");

    // 3. Compatibilidad CPU simulada (Intel Hybrid P/E-Cores y AMD Ryzen X3D Dual CCD)
    TestSimulatedHybridTopology();
    TestSimulatedDualCcdTopology();

    // 4. Topología real del equipo actual
    var topo = CpuTopologyService.Detect();
    Assert(topo.PhysicalCores >= 1 && topo.LogicalProcessors >= topo.PhysicalCores, "Topología real válida");

    // 5. Standby List, resolución real del temporizador y latencia Thread.Sleep(1)
    var memList = StandbyListService.GetMemoryListSnapshot();
    Assert(memList.Supported && memList.StandbyMb >= 0 && memList.FreeMb >= 0, "StandbyListSnapshot válido");
    var sysRes = StandbyListService.QuerySystemTimerResolution();
    Assert(sysRes.Supported && sysRes.CurrentMs > 0 && sysRes.MinMs <= sysRes.CurrentMs && sysRes.CurrentMs <= sysRes.MaxMs, "NtQueryTimerResolution válido");
    var timer = StandbyListService.MeasureSleepPrecision(10);
    Assert(timer.SamplesMs.Length == 10 && timer.AverageWakeMs > 0 && timer.P99WakeMs >= timer.AverageWakeMs && timer.SystemTimerCurrentMs > 0, "Latencia de despertar y SysTimer consistentes");

    // 6. Rendimiento en ejecución de servicios en segundo plano (10 ticks)
    using var latencySvc = new LatencyAndInterruptService();
    using var revLimiter = new RevLimiterService();
    _ = latencySvc.SampleDpc(); // warmup
    var swMem = Stopwatch.StartNew();
    for (var i = 0; i < 10; i++) _ = StandbyListService.GetMemoryListSnapshot();
    swMem.Stop();
    var swDpc = Stopwatch.StartNew();
    for (var i = 0; i < 10; i++) _ = latencySvc.SampleDpc();
    swDpc.Stop();
    var swPb = Stopwatch.StartNew();
    for (var i = 0; i < 10; i++) revLimiter.Tick(true);
    swPb.Stop();
    var avgMemMs = swMem.Elapsed.TotalMilliseconds / 10.0;
    var avgDpcMs = swDpc.Elapsed.TotalMilliseconds / 10.0;
    var avgPbMs = swPb.Elapsed.TotalMilliseconds / 10.0;
    revLimiter.RestoreAll();
    Assert(revLimiter.ActiveThrottledCount == 0, "RevLimiter restauró todos los procesos");

    // 7. Protección de procesos críticos y detección de juegos
    Assert(ProcessProtection.IsCriticalProcessName("csrss"), "csrss protegido");
    Assert(ProcessProtection.IsCriticalProcessName("Memory Compression"), "Memory Compression protegido");
    Assert(!ProcessProtection.CanTrimProcess(100, "lsass", new HashSet<int>()), "lsass no recortable");
    Assert(!ProcessProtection.CanTrimProcess(100, "dwm", new HashSet<int>()), "dwm no recortable (evita stutter)");
    Assert(!ProcessProtection.CanTrimProcess(100, "explorer", new HashSet<int>()), "explorer no recortable");
    Assert(!ProcessProtection.CanTrimProcess(100, "audiodg", new HashSet<int>()), "audiodg no recortable");
    Assert(ProcessProtection.IsProtectedFromThrottling("dwm"), "dwm nunca se baja de prioridad");
    Assert(ProcessProtection.IsProtectedFromThrottling("audiodg"), "audiodg nunca se baja de prioridad");
    Assert(ProcessProtection.IsProtectedFromManagement("dwm"), "dwm no se puede suspender/finalizar");
    Assert(ProcessProtection.CanTrimProcess(100, "notepad", new HashSet<int>()), "un proceso normal sigue siendo recortable");
    var gameProtection = new ProcessProtectionSnapshot(new HashSet<int>(), true, false);
    Assert(!gameProtection.SkipWorkingSetTrim,
        "un juego abierto permite recortar solo procesos secundarios no protegidos");
    Assert(gameProtection.SkipStandbyPurge,
        "un juego abierto impide purgar Standby para evitar tirones");
    var failedProtection = new ProcessProtectionSnapshot(new HashSet<int>(), false, true);
    Assert(failedProtection.SkipWorkingSetTrim && failedProtection.SkipStandbyPurge,
        "una detección fallida impide recortar working sets y purgar Standby");
    Assert(ProcessProtection.IsGameProcess("cs2", @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"), "Juego Steam detectado");
    Assert(!ProcessProtection.IsGameProcess("steamwebhelper", @"C:\Program Files (x86)\Steam\steamwebhelper.exe"), "Launcher excluido de juegos");

    // 8. Valores seguros por defecto en AppSettings
    var defaults = new AppSettings();
    Assert(!defaults.RevLimiterEnabled && !defaults.RamAutoEnabled && !defaults.StandbyWatcherEnabled,
        "Módulos experimentales desactivados por defecto");

    // 9. Prueba de ciclo prolongado de servicios en segundo plano (SyncResidentServicesLoop)
    var vm = new GearShift.ViewModels.MainViewModel();
    try
    {
        var savedPb = vm.RevLimiterEnabled;
        var savedAuto = vm.RamAutoEnabled;

        vm.RevLimiterEnabled = true;
        vm.RamAutoEnabled = true;
        System.Threading.Thread.Sleep(4500); // > 2 ciclos de PeriodicTimer

        for (var k = 0; k < 5; k++)
        {
            vm.RevLimiterEnabled = false;
            vm.RamAutoEnabled = false;
            vm.RevLimiterEnabled = true;
            vm.RamAutoEnabled = true;
        }
        System.Threading.Thread.Sleep(2200);
        vm.StopResidentServicesLoop();

        // 10. Motor residente: EngineService ejecuta RevLimiter/Standby y la UI cede el control al motor
        vm.EngineRunning = true;
        Assert(vm.RevLimiterStatusText.Contains("motor", StringComparison.OrdinalIgnoreCase),
            "UI cede estado RevLimiter al motor cuando EngineRunning=true");
        vm.EngineRunning = false;

        using (var engine = new EngineService(new SettingsService(), new MemoryService(), new CleanerService(), new ProcessManagerService()))
        {
            engine.RunResidentCycle();
        }

        vm.RevLimiterEnabled = savedPb;
        vm.RamAutoEnabled = savedAuto;
    }
    finally
    {
        vm.Dispose();
    }

    TestMemoryCleanerSkipsWhileGameIsRunning(tempDir);

    RunHardeningStressTests(tempDir, sysInfo);

    TestBackupFiles(tempDir);
    TestVisualEffectsMask();

    TestGpuVfGridAndVoltageLimit();
    TestGpuLegacyGenerationCompatibility();
    TestViewsLoadWithThemeTokens();
    TestFanCurveEffectiveBehavior();
    TestPresentMonCsvAnalyzer();
    TestGameEnginePolicies();
    TestAutopilotDiagnostic();

    Console.WriteLine($"OK_PHASE3: CPU={topo.SummaryText} | SysTimer={sysRes.CurrentMs:F2} ms ({sysRes.MinMs:F2}-{sysRes.MaxMs:F2}) | StandbyAvg={avgMemMs:F2} ms | DpcAvg={avgDpcMs:F2} ms | RevLimiterAvg={avgPbMs:F2} ms | SleepWakeAvg={timer.AverageWakeMs:F2} ms");
    return 0;
}
finally
{
    try { Registry.CurrentUser.DeleteSubKeyTree(regSubKey, false); } catch { }
    try { Directory.Delete(tempDir, true); } catch { }
}

static void TestViewsLoadWithThemeTokens()
{
    Exception? failure = null;
    var thread = new System.Threading.Thread(() =>
    {
        try
        {
            var app = new System.Windows.Application();
            app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/GearShift;component/Themes/Theme.xaml", UriKind.Absolute)
            });
            app.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/GearShift;component/Themes/Strings.es.xaml", UriKind.Absolute)
            });
            foreach (var key in new[] { "RadiusSm", "RadiusMd", "RadiusLg" })
            {
                if (app.TryFindResource(key) is not System.Windows.CornerRadius)
                    throw new InvalidOperationException($"{key} debe ser CornerRadius");
            }

            var views = new (string Name, Func<object> Create)[]
            {
                ("HomeView", () => new GearShift.Views.HomeView()),
                ("OptimizationsView", () => new GearShift.Views.OptimizationsView()),
                ("ControlCenterView", () => new GearShift.Views.ControlCenterView()),
                ("LatencyNetworkView", () => new GearShift.Views.LatencyNetworkView()),
                ("MemoryCleanerView", () => new GearShift.Views.MemoryCleanerView()),
                ("GpuView", () => new GearShift.Views.GpuView()),
                ("SettingsView", () => new GearShift.Views.SettingsView()),
                ("CleanerView", () => new GearShift.Views.CleanerView()),
                ("DebloatView", () => new GearShift.Views.DebloatView()),
                ("GameEngineView", () => new GearShift.Views.GameEngineView()),
                ("LogView", () => new GearShift.Views.LogView()),
                ("RamView", () => new GearShift.Views.RamView()),
                ("RevertView", () => new GearShift.Views.RevertView()),
                ("StartupView", () => new GearShift.Views.StartupView()),
                ("TweaksView", () => new GearShift.Views.TweaksView()),
                ("ShortcutsDialog", () => new GearShift.Views.ShortcutsDialog())
            };

            foreach (var view in views)
            {
                try
                {
                    _ = view.Create();
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"No se pudo cargar {view.Name}: {ex.Message}", ex);
                }
            }
        }
        catch (Exception ex)
        {
            failure = ex;
        }
    });
    thread.SetApartmentState(System.Threading.ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure is not null)
        throw new InvalidOperationException("XAML view load failed", failure);
}

static void TestGameEnginePolicies()
{
    var hybrid = new CpuTopologyInfo(6, 8, true, true, 4, 4, 1, false,
        0xFF, 0x0F, 0xF0, 0xFF, 0, 0b1111_0101);
    Assert(GameSessionService.ResolveCpuMask("Auto", hybrid) == 0x0F, "Afinidad automática a P-Cores en híbrido");
    Assert(GameSessionService.ResolveCpuMask("PCores", hybrid) == 0x0F, "Preset P-Cores");
    Assert(GameSessionService.ResolveCpuMask("NoSmt", hybrid) == 0b1111_0101, "Preset sin SMT");
    Assert(GameSessionService.ResolveCpuMask("All", hybrid) == 0xFF, "Preset todos");

    var dualCcd = new CpuTopologyInfo(8, 16, true, false, 16, 0, 2, true,
        0xFFFF, 0xFFFF, 0, 0x00FF, 0xFF00, 0x5555);
    Assert(GameSessionService.ResolveCpuMask("Auto", dualCcd) == 0x00FF, "Afinidad automática a CCD0 en doble CCD");
    Assert(GameSessionService.ResolveCpuMask("Ccd0", dualCcd) == 0x00FF, "Preset CCD0");

    var regular = new CpuTopologyInfo(6, 12, true, false, 12, 0, 1, false,
        0xFFF, 0xFFF, 0, 0xFFF, 0, 0x555);
    Assert(GameSessionService.ResolveCpuMask("Auto", regular) == 0xFFF, "Equipo estándar no restringe núcleos");
    Assert(GameSessionService.ResolveCpuMask("NoSmt", regular) == 0x555, "Preset sin SMT en estándar");

    var schemes = new[] { GameSessionService.HighPerformanceGuid, GameSessionService.BalancedGuid };
    Assert(GameSessionService.ChoosePowerScheme("Auto", schemes) == GameSessionService.HighPerformanceGuid, "Plan automático elige alto rendimiento");
    Assert(GameSessionService.ChoosePowerScheme("Balanced", schemes) == GameSessionService.BalancedGuid, "Plan equilibrado disponible");
    Assert(GameSessionService.ChoosePowerScheme("Ultimate", schemes) == GameSessionService.HighPerformanceGuid, "Plan máximo cae a alto rendimiento si falta");
    Assert(GameSessionService.ChoosePowerScheme("Balanced", new[] { GameSessionService.HighPerformanceGuid }) == null, "Plan no disponible no se inventa");

    var settings = new AppSettings
    {
        GameEngineCpuAffinity = true,
        GameEngineCpuPreset = "Ccd0",
        GameEngineTimer = true,
        GameEngineTimerMs = 0.5,
        GameEnginePowerPlan = true,
        GameEnginePowerPlanMode = "High",
        GameEngineNvDrs = true
    };
    var auto = GameSessionService.ResolvePolicy(settings, null);
    Assert(auto.CpuPreset == "Ccd0" && Math.Abs(auto.TimerMs - 0.5) < 0.001 && auto.PowerPlanMode == "High"
        && auto.NvLowLatencyMode == 1, "Política automática usa los valores globales");
    var custom = new GameProfile
    {
        Executable = "Game", Enabled = true, UseAuto = false,
        CpuAffinityEnabled = false, CpuAffinityPreset = "pcores",
        TimerEnabled = true, TimerResolutionMs = 0.7,
        PowerPlanEnabled = false, PowerPlanMode = "Ultra",
        NvDrsEnabled = true, NvLowLatencyMode = 9, NvPowerMode = 5, NvFrameLimitFps = 12
    };
    var policy = GameSessionService.ResolvePolicy(settings, custom);
    Assert(!policy.CpuAffinityEnabled && policy.CpuPreset == "PCores", "Perfil propio personaliza CPU");
    Assert(Math.Abs(policy.TimerMs - 0.5) < 0.001 && !policy.PowerPlanEnabled && policy.PowerPlanMode == "Auto",
        "Perfil propio normaliza temporizador y plan");
    Assert(policy.NvLowLatencyMode == 2 && policy.NvPowerMode == 1 && policy.NvFrameLimitFps == 0,
        "Perfil propio limita valores NvAPI");

    Assert(GameSessionService.FindMatchingProfile(settings, "GAME") is null, "Sin perfil propio no hay coincidencia");
    settings.GameProfiles.Add(new GameProfile { Executable = "MyGame", Enabled = true });
    Assert(GameSessionService.FindMatchingProfile(settings, "mygame")?.Executable == "MyGame", "Perfil de juego sin distinguir mayúsculas");
    settings.GameProfiles[0].Enabled = false;
    Assert(GameSessionService.FindMatchingProfile(settings, "mygame") is { Enabled: false }, "Perfil desactivado se localiza para no aplicar nada");

    Assert(GameProfileValues.NormalizeExecutable(@"C:\Games\Foo.exe") == "Foo", "Ejecutable normalizado");
    Assert(GameProfileValues.NormalizeFpsLimit(10) == 0 && GameProfileValues.NormalizeFpsLimit(60) == 60,
        "Límite de FPS seguro");
    Assert(GameProfileValues.NormalizeTimerMs(0.7) == 0.5 && GameProfileValues.NormalizeTimerMs(0.9) == 1.0,
        "Resolución de temporizador normalizada");

    var path = Path.Combine(Path.GetTempPath(), "GearShift-game-profiles-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        File.WriteAllText(path, """
        {"GameProfiles":[{"Executable":"C:\\Games\\Foo.exe","DisplayName":" Foo ","UseAuto":false,"CpuAffinityPreset":"pcores","TimerResolutionMs":0.7,"PowerPlanMode":"Ultra","NvLowLatencyMode":9,"NvPowerMode":-2,"NvFrameLimitFps":12},{"Executable":"foo","DisplayName":"Dup"}]}
        """);
        var normalized = new SettingsService(path).Current;
        Assert(normalized.GameProfiles.Count == 1, "Normalización elimina perfiles de juego duplicados");
        var profile = normalized.GameProfiles[0];
        Assert(profile.Executable == "Foo" && profile.DisplayName == "Foo", "Normalización limpia ejecutable y nombre");
        Assert(profile.CpuAffinityPreset == "PCores" && profile.TimerResolutionMs == 0.5 && profile.PowerPlanMode == "Auto",
            "Normalización corrige valores de perfil de juego");
        Assert(profile.NvLowLatencyMode == 2 && profile.NvPowerMode == 0 && profile.NvFrameLimitFps == 0,
            "Normalización corrige ajustes NvAPI del perfil");
    }
    finally
    {
        try { File.Delete(path); } catch { }
    }
    Console.WriteLine("OK_GAME_ENGINE: perfil automático, afinidad por topología, plan de energía, NvAPI DRS y perfiles por juego");
}

static void TestAutopilotDiagnostic()
{
    var system = new SystemSnapshot
    {
        Cpu = "Test CPU",
        Ram = "16 GB",
        Gpu = "Test GPU",
        IsLaptop = false
    };
    var topology = new CpuTopologyInfo(4, 8, true, false, 8, 0, 1, false,
        0xFF, 0xFF, 0, 0xFF, 0, 0x55);
    var memory = new MemoryListSnapshot(0, 0, 0, 0, false);
    var dpc = new DpcSample(0, 0, 0, "Sin muestrear", "");

    var noTweaks = TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, memory, dpc, isLaptop: false, appliedTweaksCount: 0);
    var manyTweaks = TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, memory, dpc, isLaptop: false, appliedTweaksCount: 6);
    Assert(noTweaks.Score == manyTweaks.Score,
        "Autopilot score does not reward tweak count");
    var highStandby = TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, new MemoryListSnapshot(4096, 0, 0, 0, true), dpc,
        isLaptop: false, appliedTweaksCount: 0);
    Assert(noTweaks.Score == highStandby.Score,
        "Unavailable memory telemetry does not score as healthy memory");
    Assert(noTweaks.Score == 70,
        "Unavailable DPC telemetry does not increase the Autopilot score");
    Assert(!noTweaks.Findings.Any(finding => finding.Contains("Latencia DPC/ISR saludable", StringComparison.Ordinal)),
        "Unavailable DPC telemetry is not reported as healthy");
    var unavailableBottleneck = TelemetryAndBenchmarkService.CaptureBottleneckSample(
        0, null, dpc, new MemoryListSnapshot(0, 0, 0, 0, true));
    Assert(unavailableBottleneck.BottleneckSource.Contains("no disponible", StringComparison.OrdinalIgnoreCase),
        "Bottleneck summary marks unavailable DPC telemetry as a partial result");
    var unavailableBenchmark = TelemetryAndBenchmarkService.BuildSession(
        "Test", new[] { unavailableBottleneck }, Array.Empty<double>());
    Assert(!unavailableBenchmark.HasDpcData,
        "Benchmark excludes unavailable DPC telemetry from its measured data");
    var healthyDpc = new DpcSample(0, 0, 0, "Óptima (sin picos DPC/ISR)", "Carga de interrupciones estable.", true);
    var healthyDpcReport = TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, memory, healthyDpc, isLaptop: false, appliedTweaksCount: 0);
    Assert(healthyDpcReport.Score == noTweaks.Score + 15,
        "Autopilot awards its DPC health adjustment only when telemetry is available");
    var healthyMemory = TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, new MemoryListSnapshot(0, 0, 0, 0, true), dpc,
        isLaptop: false, appliedTweaksCount: 0);
    Assert(healthyMemory.Score > noTweaks.Score,
        "Supported healthy memory receives its measured score adjustment");
    Assert(noTweaks.RecommendedKind == ProfileKind.Basico,
        "Desktop Autopilot recommendation defaults to a daily-use profile");
    Assert(noTweaks.RecommendedProfileName == "Diario",
        "Desktop Autopilot recommendation uses the visible daily profile name");
    Assert(TelemetryAndBenchmarkService.RunAutopilotDiagnostic(
        system, topology, memory, dpc, isLaptop: true, appliedTweaksCount: 0).RecommendedKind == ProfileKind.Portatil,
        "Laptop Autopilot recommendation preserves battery-conscious profile");
}

static void TestSimulatedHybridTopology()
{
    // 2 P-Cores (4 hilos: 0..3, eff=1) + 4 E-Cores (4 hilos: 4..7, eff=0), 1 L3 (0xFF)
    var entries = new List<byte[]>();
    entries.Add(BuildCoreEntry(0b0000_0011, 1));
    entries.Add(BuildCoreEntry(0b0000_1100, 1));
    for (var i = 4; i < 8; i++) entries.Add(BuildCoreEntry(1L << i, 0));
    entries.Add(BuildL3CacheEntry(0xFF));

    var info = ParseEntries(entries, 8);
    Assert(info.IsHybrid && info.PhysicalCores == 6 && info.LogicalProcessors == 8, "Intel Hybrid detectado");
    Assert(info.PCoresMask == 0b0000_1111 && info.ECoresMask == 0b1111_0000, "Máscaras P/E-Cores exactas");
    Assert(info.NoSmtMask == 0b1111_0101, "NoSmtMask exacto en híbrido");
}

static void TestSimulatedDualCcdTopology()
{
    // 8 núcleos / 16 hilos en 2 CCDs (0..7 y 8..15), eff=0 en todos
    var entries = new List<byte[]>();
    for (var c = 0; c < 8; c++)
        entries.Add(BuildCoreEntry(0b11L << (c * 2), 0));
    entries.Add(BuildL3CacheEntry(0x00FF));
    entries.Add(BuildL3CacheEntry(0xFF00));

    var info = ParseEntries(entries, 16);
    Assert(!info.IsHybrid && info.IsDualCcd && info.L3CacheCount == 2, "AMD Dual CCD detectado");
    Assert(info.Ccd0Mask == 0x00FF && info.Ccd1Mask == 0xFF00, "Máscaras CCD0/CCD1 exactas");
}

static CpuTopologyInfo ParseEntries(List<byte[]> entries, int logicalCount)
{
    var total = 0;
    foreach (var e in entries) total += e.Length;
    var ptr = Marshal.AllocHGlobal(total);
    try
    {
        var off = 0;
        foreach (var e in entries)
        {
            Marshal.Copy(e, 0, ptr + off, e.Length);
            off += e.Length;
        }
        return CpuTopologyService.ParseLogicalProcessorBuffer(ptr, total, logicalCount);
    }
    finally { Marshal.FreeHGlobal(ptr); }
}

static byte[] BuildCoreEntry(long mask, byte efficiency)
{
    var size = 32 + IntPtr.Size;
    var b = new byte[size];
    BitConverter.GetBytes(0).CopyTo(b, 0);      // RelationProcessorCore
    BitConverter.GetBytes(size).CopyTo(b, 4);
    b[9] = efficiency;
    BitConverter.GetBytes((short)1).CopyTo(b, 30); // GroupCount = 1
    BitConverter.GetBytes(mask).CopyTo(b, 32);
    return b;
}

static byte[] BuildL3CacheEntry(long mask)
{
    var size = 40 + IntPtr.Size;
    var b = new byte[size];
    BitConverter.GetBytes(2).CopyTo(b, 0);      // RelationCache
    BitConverter.GetBytes(size).CopyTo(b, 4);
    b[8] = 3;                                   // Level 3
    BitConverter.GetBytes((short)1).CopyTo(b, 38); // GroupCount = 1
    BitConverter.GetBytes(mask).CopyTo(b, 40);
    return b;
}

static void Assert(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("Falló la prueba: " + label);
}

static void TestBackupFiles(string tempDir)
{
    var dir = Path.Combine(tempDir, "respaldos");
    Directory.CreateDirectory(dir);

    // Un valor original por plan: añadir o quitar otro no toca los que ya había.
    var plans = Path.Combine(dir, "plan.json");
    Assert(PowerSettingsService.RememberPlanValue(plans, "plan-a", 10), "Primer plan anotado");
    Assert(PowerSettingsService.RememberPlanValue(plans, "plan-b", 50), "Segundo plan anotado");
    Assert(!PowerSettingsService.RememberPlanValue(plans, "PLAN-A", 100), "Un plan conocido conserva su valor original");
    PowerSettingsService.ForgetPlanValue(plans, "plan-b");
    Assert(PowerSettingsService.LoadPlanValues(plans) is [{ SchemeGuid: "plan-a", OriginalAcValue: 10 }], "Queda solo el plan A con su valor");

    // Formatos de versiones anteriores: un solo plan, o Core Parking sin plan.
    File.WriteAllText(plans, """{"SchemeGuid":"plan-c","OriginalAcValue":2}""");
    Assert(PowerSettingsService.LoadPlanValues(plans) is [{ SchemeGuid: "plan-c", OriginalAcValue: 2 }], "Formato anterior con plan");
    File.WriteAllText(plans, """{"PreviousAcPercent":25}""");
    Assert(PowerSettingsService.LoadPlanValues(plans) is [{ SchemeGuid: "SCHEME_CURRENT", OriginalAcValue: 25 }], "Formato anterior sin plan");

    // Un respaldo dañado no se pisa, y si no se puede guardar se avisa: sin respaldo no hay cambio.
    File.WriteAllText(plans, "[{");
    AssertThrows(() => PowerSettingsService.RememberPlanValue(plans, "plan-d", 1), "Un respaldo dañado detiene el cambio");
    Assert(File.ReadAllText(plans) == "[{", "El respaldo dañado se conserva");
    var blocked = Path.Combine(dir, "bloqueado.json");
    Directory.CreateDirectory(blocked);
    AssertThrows(() => PowerSettingsService.SavePlanValues(blocked, new() { new("plan-a", 1) }), "Un guardado fallido lanza");
    Assert(!Directory.EnumerateFiles(dir, "*.tmp").Any(), "Un guardado fallido no deja temporales");

    // Importar desde la portátil: las exclusiones de Defender se suman y solo se admiten rutas completas.
    var source = Path.Combine(dir, "portatil");
    var target = Path.Combine(dir, "instalada");
    Directory.CreateDirectory(source);
    Directory.CreateDirectory(target);
    var games = Path.Combine(dir, "Juegos");
    var steam = Path.Combine(dir, "Steam");
    var incoming = Path.Combine(source, "defender-exclusions.json");
    var stored = Path.Combine(target, "defender-exclusions.json");
    File.WriteAllText(stored, JsonSerializer.Serialize(new[] { games }));
    File.WriteAllText(incoming, JsonSerializer.Serialize(new[] { games.ToUpperInvariant(), steam }));
    Assert(BackupImportService.ImportFrom(source, target) is { Imported: 1, Invalid: 0, Error: null }, "Exclusiones importadas");
    Assert(JsonSerializer.Deserialize<string[]>(File.ReadAllText(stored))!.SequenceEqual(new[] { games, steam }), "Exclusiones sumadas sin repetir");
    Assert(BackupImportService.ImportFrom(source, target) is { Imported: 0, Existing: 1 }, "Importar otra vez no cambia nada");
    foreach (var invalid in new[] { """["relativa"]""", "[null]", """{"a":1}""", "[]" })
    {
        File.WriteAllText(incoming, invalid);
        Assert(BackupImportService.ImportFrom(source, target) is { Imported: 0, Invalid: 1 }, "Lista de exclusiones no válida: " + invalid);
    }
    Assert(JsonSerializer.Deserialize<string[]>(File.ReadAllText(stored))!.Length == 2, "Una lista no válida no toca la guardada");

    Console.WriteLine("OK_BACKUP_FILES: valores por plan, formatos anteriores, guardado fallido e importación de exclusiones");
}

static void AssertThrows(Action action, string label)
{
    try { action(); }
    catch { return; }
    Assert(false, label);
}

static void TestVisualEffectsMask()
{
    // El perfil debe conservar el aspecto (sombras, menús, tooltips) y apagar solo lo
    // que no se nota: desplazamiento suave y animación interna de controles.
    var target = VisualEffectsService.BuildTargetMask(null);
    Assert(target.Length == 8, "Máscara de efectos con tamaño estándar");
    Assert(VisualEffectsService.IsMaskOnTarget(target), "Máscara de efectos en objetivo");
    Assert((target[0] & 0x08) == 0, "Desplazamiento suave desactivado");
    Assert((target[4] & 0x02) == 0, "Animación interna de controles desactivada");
    Assert((target[0] & 0x02) != 0 && (target[0] & 0x04) != 0, "Menús y cuadros combinados conservados");
    Assert((target[1] & 0x3E) == 0x3E, "Fundidos, tooltips y sombra del puntero conservados");
    Assert((target[2] & 0x04) != 0, "Sombras de ventanas conservadas");

    // Los bits ajenos al perfil y los bytes extra se respetan.
    var custom = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xAA, 0x55 };
    var adjusted = VisualEffectsService.BuildTargetMask(custom);
    Assert(adjusted.Length == 10, "Se respeta el tamaño de la máscara existente");
    Assert((adjusted[0] & 0x10) != 0 && (adjusted[3] & 0x80) != 0, "Bits ajenos intactos");
    Assert(adjusted[8] == 0xAA && adjusted[9] == 0x55, "Bytes extra intactos");

    // La máscara predeterminada no debe confundirse con el perfil aplicado.
    Assert(!VisualEffectsService.IsMaskOnTarget(new byte[] { 0x9E, 0x3E, 0x07, 0x80, 0x12, 0, 0, 0 }),
        "La máscara predeterminada no se detecta como aplicada");

    Assert(VisualEffectsService.Targets.Count + 1 == VisualEffectsService.BackedUpValueCount,
        "BackedUpValueCount coincide con los valores del perfil");
    Assert(VisualEffectsService.Targets.All(t => t.Name is not ("MinAnimate" or "EnableAeroPeek" or "IconsOnly")),
        "El perfil no toca Peek, miniaturas ni la animación de minimizar");

    Console.WriteLine("OK_VISUAL_EFFECTS: sombras, menús y tooltips conservados; scroll suave y animación interna desactivados");
}

static void TestMemoryCleanerSkipsWhileGameIsRunning(string tempDir)
{
    // Un ejecutable en una carpeta "\games\" se detecta como juego por la misma regla que
    // usa la app. Con él abierto se protege el juego y no se purga Standby (solo se
    // recortan procesos secundarios ocultos).
    var games = Path.Combine(tempDir, "games");
    Directory.CreateDirectory(games);
    var fakeGame = Path.Combine(games, "GearShiftFakeGame.exe");
    File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), fakeGame, true);

    using var process = Process.Start(new ProcessStartInfo(fakeGame, "/c ping -n 10 127.0.0.1 >nul")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        WorkingDirectory = games
    });
    if (process is null) return;

    try
    {
        System.Threading.Thread.Sleep(350);
        var result = new MemoryService().Clean();
        Assert(result.gameDetected, "Juego simulado detectado por la ruta");
        Assert(!result.standbyPurged, "No se purga Standby con un juego abierto");
        Assert(result.protectedProcesses >= 1, "El juego detectado queda protegido del recorte");
    }
    finally
    {
        try { if (!process.HasExited) process.Kill(true); } catch { }
    }
}

static void TestPresentMonCsvAnalyzer()
{
    var lines = new List<string>
    {
        "Application,ProcessID,SwapChainAddress,MsBetweenDisplayChange,MsBetweenPresents,MsClickToPhotonLatency,MsPCLatency,DisplayLatency"
    };
    for (var i = 0; i < 100; i++)
    {
        var frameMs = i == 99 ? "33.34" : "16.67";
        var clickLatency = (18 + i % 3).ToString(System.Globalization.CultureInfo.InvariantCulture);
        lines.Add($"\"My, Game.exe\",123,0xABC,{frameMs},{frameMs},{clickLatency},12,24");
    }
    // A different process must not be merged into the game's frame-time distribution.
    lines.Add("Overlay.exe,456,0xDEF,100,100,NA,NA,NA");

    var metrics = PresentMonCsvAnalyzer.Analyze(string.Join(Environment.NewLine, lines));
    Assert(metrics.Application == "My, Game.exe" && metrics.FrameCount == 100,
        "PresentMon CSV parses quoted names and selects the busiest process/swap chain");
    Assert(metrics.FrameTimeMetric == "MsBetweenDisplayChange" && metrics.HasOtherCaptures,
        "PresentMon prefers displayed-frame intervals and flags mixed captures");
    Assert(metrics.AverageFps > 59 && metrics.AverageFps < 60
        && metrics.OnePercentLowFps > 29 && metrics.OnePercentLowFps < 31,
        "PresentMon average FPS and slowest-one-percent low use measured frame times");
    Assert(metrics.LatencyMetric == "MsClickToPhotonLatency"
        && metrics.AverageLatencyMs.HasValue && metrics.AverageLatencyMs.Value >= 18 && metrics.AverageLatencyMs.Value <= 20
        && metrics.P95LatencyMs.HasValue && metrics.P95LatencyMs.Value >= 19 && metrics.P95LatencyMs.Value <= 20,
        "PresentMon imports input-to-photon latency when available");
    Assert(metrics.IsShortCapture, "PresentMon marks samples under 1,000 frames as short");

    var fallback = PresentMonCsvAnalyzer.Analyze(
        "Application,MsBetweenDisplayChange,MsBetweenPresents\nGame.exe,NA,17\nGame.exe,NA,18");
    Assert(fallback.FrameTimeMetric == "MsBetweenPresents" && fallback.FrameCount == 2,
        "PresentMon falls back to present intervals when display timing is unavailable");

    var invalidRejected = false;
    try { _ = PresentMonCsvAnalyzer.Analyze("Application,ProcessID\nGame.exe,1"); }
    catch (InvalidDataException) { invalidRejected = true; }
    Assert(invalidRejected, "PresentMon rejects CSVs without recognized frame-time data");
}

static void TestGpuVfGridAndVoltageLimit()
{
    Assert(GpuVfCurveMath.NormalizeMaxVoltage(887) == 887,
        "La selección de voltaje conserva escalones que no coinciden con 25 mV");
    Assert(GpuVfCurveMath.NormalizeMaxVoltage(0) == 0,
        "Cero desactiva el límite máximo de voltaje");

    var curve = new List<GpuVfPoint>();
    var index = 0;
    for (int v = 450, f = 800; v <= 1250; v += 25, f += 30, index++)
        curve.Add(new GpuVfPoint(index, v, f));

    var grid = GpuVfCurveMath.CreateGridPoints(curve);
    Assert(grid.Count >= 2 && grid.First().VoltageMv == 450 && grid.Last().VoltageMv == 1250,
        "Rejilla V/F cubre de 450 mV al voltaje máximo real");
    Assert(grid.All(p => (p.VoltageMv - 450) % 25 == 0), "Rejilla V/F con paso fijo de 25 mV");
    Assert(grid.All(p => p.FrequencyMhz == p.BaseFrequencyMhz), "Rejilla sin editar conserva la curva base");

    var edited = grid
        .Select(p => new GpuVfControlPoint(p.VoltageMv,
            p.VoltageMv == 900 ? p.FrequencyMhz + 150 : p.FrequencyMhz, p.BaseFrequencyMhz))
        .ToList();
    var noLimit = GpuVfCurveMath.BuildTargets(curve, edited, 0, 0);
    var targets = GpuVfCurveMath.BuildTargets(curve, edited, 0, 900);
    var limitAboveGpuRange = GpuVfCurveMath.BuildTargets(curve, edited, 0, 1500);
    Assert(limitAboveGpuRange.OrderBy(kv => kv.Key).SequenceEqual(noLimit.OrderBy(kv => kv.Key)),
        "Un límite superior al voltaje máximo real no altera la curva");
    var indexAt900 = curve.First(p => p.VoltageMv == 900).Index;
    var cap = targets[indexAt900];
    Assert(cap == noLimit[indexAt900], "El límite conserva la frecuencia alcanzada en el voltaje límite y aplana los superiores");
    Assert(targets.Where(kv => kv.Key >= indexAt900).All(kv => kv.Value == cap),
        "El límite de voltaje aplana todos los puntos desde 900 mV");
    var lowerAltered = curve
        .Where(p => p.VoltageMv < 900)
        .Any(p => targets[p.Index] != noLimit[p.Index]);
    Assert(!lowerAltered, "El límite de voltaje no altera los puntos inferiores");

    // Un pico de frecuencia por debajo del corte no debe volver a elevar el límite durante
    // la corrección de monotonía (regresión: el cap seleccionado quedaba superado).
    var peaked = grid.Select(p => new GpuVfControlPoint(
        p.VoltageMv,
        p.FrequencyMhz + (p.VoltageMv == 875 ? 300 : 0),
        p.BaseFrequencyMhz)).ToList();
    var peakedUncapped = GpuVfCurveMath.BuildTargets(curve, peaked, 0, 0);
    var peakedCapped = GpuVfCurveMath.BuildTargets(curve, peaked, 0, 900);
    var capFrequency = peakedCapped[indexAt900];
    Assert(peakedUncapped[curve.First(p => p.VoltageMv == 875).Index] > capFrequency,
        "La fixture reproduce un pico por encima de la frecuencia de corte");
    Assert(curve.Where(p => p.VoltageMv >= 900).All(p => peakedCapped[p.Index] == capFrequency),
        "Un pico previo no eleva ni rompe la meseta del límite de voltaje");
    Assert(curve.Where(p => p.VoltageMv < 900).All(p => peakedCapped[p.Index] <= capFrequency),
        "La curva previa al corte nunca supera la frecuencia capada");

    var oldSaved = new List<GpuVfControlPoint>
    {
        new(450, 800, 800),
        new(700, 800 + 5 * 30 + 150, 800 + 5 * 30),
        new(1000, 800 + 10 * 30 + 150, 800 + 10 * 30),
        new(1250, 800 + 15 * 30 + 150, 800 + 15 * 30)
    };
    var migrated = GpuVfCurveMath.ApplySavedShape(oldSaved, curve);
    var at900 = migrated.First(p => p.VoltageMv == 900);
    Assert(migrated.Count > 8 && Math.Abs(at900.FrequencyMhz - (at900.BaseFrequencyMhz + 150)) <= 15,
        "Curvas antiguas se migran a la rejilla conservando su forma");
}

/// <summary>
/// Compatibilidad con generaciones antiguas (Maxwell GTX 900, Pascal GTX 1000, Turing GTX 16):
/// los estados NVAPI_NOT_SUPPORTED se clasifican como «no disponible» y la matemática de la
/// curva V/F debe comportarse correctamente con curvas de menos escalones y techo menor.
/// </summary>
static void TestGpuLegacyGenerationCompatibility()
{
    Assert(NvApi.IsUnsupported(NvApi.NotSupported), "NVAPI_NO_IMPLEMENTATION se clasifica como no soportado");
    Assert(NvApi.IsUnsupported(NvApi.FeatureNotSupported), "NVAPI_NOT_SUPPORTED se clasifica como no soportado");
    Assert(!NvApi.IsUnsupported(NvApi.Ok), "OK no es un estado de no-soportado");
    Assert(!NvApi.IsUnsupported(-1), "El error genérico no es un estado de no-soportado");
    Assert(!NvApi.IsUnsupported(-5), "El argumento inválido no es un estado de no-soportado");

    // Curva V/F estilo Maxwell (GTX 900): menos escalones y techo de voltaje más bajo.
    var maxwell = new List<GpuVfPoint>();
    var index = 0;
    for (var voltage = 800; voltage <= 1150; voltage += 50, index++)
        maxwell.Add(new GpuVfPoint(index, voltage, 1000 + index * 45));

    var grid = GpuVfCurveMath.CreateGridPoints(maxwell);
    Assert(grid.Count >= 2, "La rejilla V/F se construye en una curva Maxwell de pocos escalones");
    Assert(grid.First().VoltageMv == 800 && grid.Last().VoltageMv == 1150,
        "La rejilla Maxwell cubre desde su voltaje mínimo real hasta el máximo");
    Assert(grid.All(p => p.FrequencyMhz == p.BaseFrequencyMhz),
        "La rejilla Maxwell sin editar conserva la curva base");

    var edited = grid
        .Select(p => new GpuVfControlPoint(p.VoltageMv, p.FrequencyMhz - 30, p.BaseFrequencyMhz))
        .ToList();
    var targets = GpuVfCurveMath.BuildTargets(maxwell, edited, 0, 1000);
    var ordered = maxwell.OrderBy(p => p.VoltageMv).ToList();

    var monotonic = true;
    for (var i = 1; i < ordered.Count; i++)
        if (targets[ordered[i].Index] < targets[ordered[i - 1].Index]) monotonic = false;
    Assert(monotonic, "La curva aplicada en una GPU Maxwell permanece monótona");

    var capIndex = ordered.First(p => p.VoltageMv >= 1000).Index;
    var cap = targets[capIndex];
    Assert(ordered.Where(p => p.VoltageMv >= 1000).All(p => targets[p.Index] == cap),
        "El límite de voltaje aplana la curva Maxwell por encima del límite");
    Assert(ordered.Where(p => p.VoltageMv < 1000).All(p => targets[p.Index] <= cap),
        "Los escalones inferiores a Maxwell no superan el techo del límite");
}

/// <summary>
/// La gráfica del ventilador dibuja FanCurvePolicy.EffectiveCurve, que debe reproducir
/// Comportamiento efectivo en temperaturas enteras, idéntico al que aplica
/// GpuControlService.ApplyFanCurve: curva del usuario tal cual (sin mínimo global desde
/// 55 °C), 100 % forzado desde 83 °C y detención de la curva a partir de 90 °C. También
/// verifica la extensión de la curva a los bordes del gráfico.
/// </summary>
static void TestFanCurveEffectiveBehavior()
{
    var points = new List<GpuFanPoint>
    {
        new(50, 10),
        new(60, 20),
        new(95, 30)
    };

    var effective = FanCurvePolicy.EffectiveCurve(points, 0, 30);
    Assert(effective.Count == FanCurvePolicy.ThermalEmergencyC - 30,
        "La curva efectiva se muestrea desde 30 °C hasta justo antes de la parada de emergencia");
    Assert(effective[^1].TemperatureC == FanCurvePolicy.ThermalEmergencyC - 1,
        "La curva efectiva no incluye temperaturas donde ya se detuvo");
    Assert(effective.First(p => p.TemperatureC == 30).FanPercent == 10,
        "Por debajo del primer punto se mantiene su valor (acotado, como en el controlador)");
    Assert(effective.First(p => p.TemperatureC == 54).FanPercent == 14,
        "Antes de 55 °C la gráfica interpola la curva del usuario sin mínimo");
    Assert(effective.First(p => p.TemperatureC == 55).FanPercent == 15,
        "Desde 55 °C se muestra la interpolación real (15 %), no un mínimo forzado");
    Assert(effective.First(p => p.TemperatureC == 82).FanPercent == 26,
        "Entre 60 y 83 °C se muestra la interpolación real (26 %), sin mínimo");
    Assert(effective.First(p => p.TemperatureC == FanCurvePolicy.ThermalThrottleC).FanPercent == 100,
        "Desde 83 °C la gráfica muestra el 100 % forzado del controlador");
    Assert(effective.Where(p => p.TemperatureC >= FanCurvePolicy.ThermalThrottleC).All(p => p.FanPercent == 100),
        "Toda la franja de 83 °C a la parada se muestra al 100 %");

    // Un punto alto del usuario no debe mostrarse por encima del 100 % forzado.
    var highPoint = FanCurvePolicy.EffectiveCurve(
        new List<GpuFanPoint> { new(80, 50) }, 0, 30);
    Assert(highPoint.First(p => p.TemperatureC == 82).FanPercent == 50,
        "Antes del techo se conserva el punto del usuario");
    Assert(highPoint.First(p => p.TemperatureC == FanCurvePolicy.ThermalThrottleC).FanPercent == 100,
        "El punto de 80 °C no impide el 100 % forzado desde 83 °C");

    // El mínimo del controlador también acota la muestra (GPU sin parada en reposo).
    var minFan = FanCurvePolicy.EffectiveCurve(
        new List<GpuFanPoint> { new(40, 0), new(90, 100) }, 30, 30);
    Assert(minFan.First(p => p.TemperatureC == 40).FanPercent == 30,
        "El mínimo del controlador se aplica también a la muestra de la gráfica");

    // Extensión a los bordes: la línea ocupa todo el eje horizontal y es idempotente.
    var raw = new List<GearShift.Views.Controls.CurveGraph.GraphPoint>
    {
        new(40, 30),
        new(95, 100)
    };
    var extended = GearShift.Views.Controls.CurveGraph.ExtendEnds(raw, 30, 100);
    Assert(extended.Count == 4 && extended[0].X == 30 && extended[0].Y == 30
        && extended[^1].X == 100 && extended[^1].Y == 100,
        "La curva se prolonga en horizontal hasta los bordes del gráfico con la Y de los extremos");
    Assert(GearShift.Views.Controls.CurveGraph.ExtendEnds(extended, 30, 100).Count == 4,
        "La extensión de bordes es idempotente");
    Assert(GearShift.Views.Controls.CurveGraph.ExtendEnds(new List<GearShift.Views.Controls.CurveGraph.GraphPoint>(), 30, 100).Count == 0,
        "Una curva vacía no se extiende");
}

static void RunHardeningStressTests(string tempDir, SystemInfoService sysInfo)
{
    // A. Recuperación ante settings.json corrupto + migración ProBalanceEnabled -> RevLimiterEnabled + clamping
    var settingsDir = Path.Combine(tempDir, "settings-stress");
    Directory.CreateDirectory(settingsDir);
    var settingsPath = Path.Combine(settingsDir, "settings.json");

    File.WriteAllText(settingsPath, "{ invalid json !!!");
    var sCorrupt = new SettingsService(settingsPath);
    Assert(sCorrupt.Current != null, "Recuperación desde JSON corrupto sin excepción");
    Assert(Directory.GetFiles(settingsDir, "settings.json.bad*").Length >= 1, "Archivo corrupto movido a .bad");

    // Respaldo .bak válido debe restaurarse al fallar el principal
    File.WriteAllText(settingsPath + ".bak", "{\"ProBalanceEnabled\":true,\"StandbyPollSeconds\":999,\"StandbyThresholdMb\":10,\"FreeRamThresholdMb\":50}");
    File.WriteAllText(settingsPath, "{ broken again");
    var sBak = new SettingsService(settingsPath);
    Assert(sBak.Current.RevLimiterEnabled, "Migración ProBalanceEnabled -> RevLimiterEnabled desde .bak");
    Assert(sBak.Current.StandbyPollSeconds == 60, "Clamping StandbyPollSeconds <= 60");
    Assert(sBak.Current.StandbyThresholdMb == 256, "Clamping StandbyThresholdMb >= 256");
    Assert(sBak.Current.FreeRamThresholdMb == 512, "Clamping FreeRamThresholdMb >= 512");

    // El antiguo vigilante Standby se migra a la optimización única de memoria.
    var watchedPath = Path.Combine(settingsDir, "standby-migration.json");
    File.WriteAllText(watchedPath, "{\"StandbyWatcherEnabled\":true}");
    var sWatched = new SettingsService(watchedPath);
    Assert(sWatched.Current.RamAutoEnabled && !sWatched.Current.StandbyWatcherEnabled,
        "Migración StandbyWatcherEnabled -> RamAutoEnabled unificado");

    // B. Concurrencia sobre SettingsService (Save + Reload + UpdateLastCleanUtc en paralelo)
    var concurrentPath = Path.Combine(settingsDir, "concurrent.json");
    var sConc = new SettingsService(concurrentPath);

    // Los valores automáticos demasiado agresivos se normalizan al cargar: limpiar RAM cada
    // 30 s con solo un 50 % de uso provoca recargas de página y tirones.
    var ramPath = Path.Combine(settingsDir, "ram-clamp.json");
    File.WriteAllText(ramPath, "{\"RamMaxUsedPercent\":50,\"RamIntervalSeconds\":30}");
    var sRam = new SettingsService(ramPath);
    Assert(sRam.Current.RamMaxUsedPercent == 70, "RamMaxUsedPercent mínimo seguro (70)");
    Assert(sRam.Current.RamIntervalSeconds == 60, "RamIntervalSeconds mínimo seguro (60)");
    var tasks = Enumerable.Range(0, 8).Select(i => Task.Run(() =>
    {
        for (var j = 0; j < 15; j++)
        {
            sConc.Save();
            sConc.Reload();
            sConc.UpdateLastCleanUtc(DateTime.UtcNow);
        }
    })).ToArray();
    Task.WaitAll(tasks);
    var sVerify = new SettingsService(concurrentPath);
    Assert(sVerify.Current != null && sVerify.Current.LastCleanUtc.HasValue, "Concurrencia SettingsService sin corrupción");

    // C. EngineService: prevención de duplicados, ciclo residente seguro, cierre limpio y reinicio
    using (var e1 = new EngineService(sVerify, new MemoryService(), new CleanerService(), new ProcessManagerService()))
    {
        var started = e1.Start();
        if (started)
        {
            using var e2 = new EngineService(sVerify, new MemoryService(), new CleanerService(), new ProcessManagerService());
            Assert(!e2.Start(), "Prevención de motor duplicado");
            e1.RunResidentCycle();
            e1.Dispose();
            Assert(!e1.IsRunning, "Liberación de estado IsRunning tras Dispose");

            using var e3 = new EngineService(sVerify, new MemoryService(), new CleanerService(), new ProcessManagerService());
            Assert(e3.Start(), "Reinicio limpio del motor tras Dispose");
        }
        else
        {
            // Si ya hay un motor externo activo en el equipo, una segunda instancia también debe ser rechazada
            using var e2 = new EngineService(sVerify, new MemoryService(), new CleanerService(), new ProcessManagerService());
            Assert(!e2.Start(), "Prevención de motor duplicado frente a proceso externo");
        }
    }

    // D. Fallo controlado de registro / permisos insuficientes sin corromper respaldos
    var failBackupDir = Path.Combine(tempDir, "fail-backup");
    Directory.CreateDirectory(failBackupDir);
    var failBackup = new BackupService(failBackupDir);
    var failTweak = new Tweak
    {
        Id = "test_protected_hklm",
        Name = "Protected HKLM Test",
        Description = "Test",
        Category = TweakCategory.Sistema,
        Reversible = true,
        RequiredRestoreEntries = 1,
        Detect = _ => false,
        Apply = ctx =>
        {
            ctx.Backup.BackupRegistryValue("test_protected_hklm", RegistryHive.LocalMachine, "64", @"SECURITY\Policy\GearShiftHardeningTest", "TestVal");
            var ok = RegistryHelper.SetValue(RegistryHive.LocalMachine, "64", @"SECURITY\Policy\GearShiftHardeningTest", "TestVal", 1, RegistryValueKind.DWord);
            return ok ? new TweakResult(true, "OK") : new TweakResult(false, "Sin permisos de escritura en HKLM");
        }
    };
    var failTs = new TweakService(failBackup, sysInfo);
    var failRes = failTs.Apply(failTweak);
    Assert(!failRes.Success, "Fallo controlado de escritura en HKLM protegido");

    // E. LatencyAndInterruptService: fallo limpio con dispositivo inexistente/sin permisos y RestoreAllStored seguro
    var lat = new LatencyAndInterruptService();
    var fakeDev = new PciInterruptDevice
    {
        FriendlyName = "Nonexistent",
        Category = "Test",
        InstanceId = @"PCI\VEN_0000&DEV_0000\NONEXISTENT_GEARSHIFT_TEST",
        RegistryPath = @"SYSTEM\CurrentControlSet\Enum\PCI\VEN_0000&DEV_0000\NONEXISTENT_GEARSHIFT_TEST\Device Parameters\Interrupt Management"
    };
    var irqOk = lat.ApplyInterruptPolicy(fakeDev, true, 1, failBackup, out var irqMsg);
    Assert(!irqOk && !string.IsNullOrWhiteSpace(irqMsg), "ApplyInterruptPolicy falla limpiamente sin permisos/dispositivo");
    Assert(!lat.ResetInterruptPolicy(fakeDev, out var resetNoBackupMsg) && !string.IsNullOrWhiteSpace(resetNoBackupMsg),
        "ResetInterruptPolicy no borra valores sin respaldo propio");
    lat.RestoreAllStored();
    CatalogAuditTests.Run();
    NonNvidiaGpuTelemetryAuditTests.Run();
    Console.WriteLine("OK_HARDENING_STRESS: SettingsRecovery + Concurrency + EngineGate + ProtectedRegistry + LatencyRestore");
}
