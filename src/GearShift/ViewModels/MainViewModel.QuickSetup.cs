using System;
using System.Linq;
using System.Threading.Tasks;
using GearShift.Models;
using L = GearShift.Services.LocalizationService;

namespace GearShift.ViewModels;

// Configuración guiada («instalar y olvidarse»): un nivel (Diario, Gamer, Entusiasta) combina
// un perfil de tweaks con un nivel de limpieza Debloat y, opcionalmente, inicia el motor.
public sealed partial class MainViewModel
{
    private bool _includeDebloatInSetup = true;
    private bool _startEngineAfterSetup;

    public bool IncludeDebloatInSetup
    {
        get => _includeDebloatInSetup;
        set { _includeDebloatInSetup = value; OnPropertyChanged(); }
    }

    public bool StartEngineAfterSetup
    {
        get => _startEngineAfterSetup;
        set { _startEngineAfterSetup = value; OnPropertyChanged(); }
    }

    /// <summary>Nivel de limpieza Debloat que corresponde a cada nivel de configuración.</summary>
    public static DebloatProfileKind DebloatLevelFor(ProfileKind level) => level switch
    {
        ProfileKind.Gaming => DebloatProfileKind.Moderado,
        ProfileKind.Avanzado => DebloatProfileKind.Todo,
        _ => DebloatProfileKind.Minimo,
    };

    /// <summary>Marca la selección del nivel sin aplicar nada; devuelve los conteos para confirmar.</summary>
    public (int Tweaks, int Debloat) PreviewQuickSetup(ProfileKind level)
    {
        ApplyProfile(level);
        var tweaks = AllTweaks.Count(t => t.Category != TweakCategory.Debloat && t.IsSelected && t.CanApply);

        int debloat = 0;
        if (IncludeDebloatInSetup)
        {
            ApplyDebloatProfile(DebloatLevelFor(level));
            debloat = AllTweaks.Count(t => t.Category == TweakCategory.Debloat && t.IsSelected && t.CanApply);
        }
        else
        {
            ClearDebloatSelection();
        }

        return (tweaks, debloat);
    }

    /// <summary>Aplica el nivel elegido con la misma selección que mostró la confirmación.</summary>
    public async Task<(int Ok, int Fail)> ApplyQuickSetupAsync(ProfileKind level)
    {
        ApplyProfile(level);
        if (IncludeDebloatInSetup) ApplyDebloatProfile(DebloatLevelFor(level));

        int ok = 0, fail = 0;
        await RunBusyAsync(vm => (ok, fail) = vm.ApplySelected());
        if (IncludeDebloatInSetup)
        {
            int dok = 0, dfail = 0;
            await RunBusyAsync(vm => (dok, dfail) = vm.ApplyDebloatSelected());
            ok += dok; fail += dfail;
        }

        if (StartEngineAfterSetup) await StartEngineAsync();

        StatusText = L.Tr("Configuración guiada aplicada: {0} ajustes y {1} limpiezas.", ok, fail);
        return (ok, fail);
    }
}