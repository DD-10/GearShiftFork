using System.IO;
using System.Linq;
using System.Xml.Linq;
using GearShift.Models;
using GearShift.Services;
using GearShift.Tweaks;

internal static class CatalogAuditTests
{
    public static void Run()
    {
        AssertProfilesAreAudienceLabeledAndLocalized();
        AssertAutopilotApplyRequiresACompletedRecommendation();
        AssertGuidedSetupCoversThreeLevels();
        AssertLanguageFilesHaveKeyParity();
        AssertEveryTextBoxHasAnAccessibleName();
        AssertThemeAccessibilityTargets();

        var script = TweakCatalog.BuildAppxRemovalScript("Microsoft.TestApp");
        Assert(script.Contains("$ErrorActionPreference = 'Stop'", StringComparison.Ordinal),
            "AppX removal treats inventory query errors as failures");
        Assert(script.Contains("Get-AppxPackage -Name $name -AllUsers -ErrorAction Stop", StringComparison.Ordinal),
            "Installed AppX inventory query is not silently ignored");
        Assert(script.Contains("Get-AppxProvisionedPackage -Online -ErrorAction Stop", StringComparison.Ordinal),
            "Provisioned AppX inventory query is not silently ignored");
        Assert(!script.Contains("-ErrorAction SilentlyContinue", StringComparison.Ordinal),
            "AppX removal does not report success after suppressed errors");
        Assert(script.IndexOf("if ($installed.Count -eq 0", StringComparison.Ordinal)
               > script.IndexOf("Get-AppxProvisionedPackage", StringComparison.Ordinal),
            "Absence is reported only after both inventories are queried");
        Assert(TweakCatalog.BuildAppxRemovalScript("Test'App").Contains("$name = 'Test''App'", StringComparison.Ordinal),
            "AppX package name is safely quoted in PowerShell");
    }

    private static void AssertEveryTextBoxHasAnAccessibleName()
    {
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var views = Path.Combine(FindRepositoryDirectory().FullName, "src", "GearShift", "Views");
        var missing = Directory.EnumerateFiles(views, "*.xaml", SearchOption.AllDirectories)
            .SelectMany(path => XDocument.Load(path).Descendants(presentation + "TextBox")
                .Where(textBox => textBox.Attribute("AutomationProperties.Name") is null)
                .Select(textBox => Path.GetFileName(path) + ":" + (string?)textBox.Attribute("{http://schemas.microsoft.com/winfx/2006/xaml}Name")))
            .ToArray();
        Assert(missing.Length == 0,
            "Every text field has an accessible name: " + string.Join(", ", missing));
    }

    private static void AssertThemeAccessibilityTargets()
    {
        ThemeService.Apply(ThemeMode.Dark, followAccent: false);
        var dark = ThemeService.Current;
        AssertControlBorderContrast(dark.Surface2, dark.ControlBorder,
            "Dark theme control boundaries meet 3:1 contrast");
        AssertControlBorderContrast(dark.Surface2, dark.ChartGrid,
            "Dark theme chart grid meets 3:1 contrast");
        Assert(ThemeService.Contrast(dark.OnDanger, dark.Danger) >= 4.5
               && ThemeService.Contrast(dark.OnDanger, dark.DangerHover) >= 4.5,
            "Dark theme danger buttons retain text contrast in all active states");
        Assert(ThemeService.Contrast(dark.FanAutoBlueText, dark.Surface2) >= 4.5,
            "Dark theme automatic-mode labels meet 4.5:1 contrast");

        ThemeService.Apply(ThemeMode.Light, followAccent: false);
        var light = ThemeService.Current;
        AssertControlBorderContrast(light.Surface2, light.ControlBorder,
            "Light theme control boundaries meet 3:1 contrast");
        AssertControlBorderContrast(light.Surface2, light.ChartGrid,
            "Light theme chart grid meets 3:1 contrast");
        Assert(ThemeService.Contrast(light.Warn, light.Surface3) >= 4.5,
            "Light theme warning text meets 4.5:1 contrast");
        var accentBadge = ThemeService.Blend(light.Bg, light.Accent, 0x1F / 255d);
        Assert(ThemeService.Contrast(light.AccentText, accentBadge) >= 4.5,
            "Light theme accent text meets 4.5:1 contrast on badges");
        Assert(ThemeService.Contrast(light.OnDanger, light.Danger) >= 4.5
               && ThemeService.Contrast(light.OnDanger, light.DangerHover) >= 4.5,
            "Light theme danger buttons retain text contrast in all active states");
        Assert(ThemeService.Contrast(light.FanAutoBlueText, light.Bg) >= 4.5,
            "Light theme automatic-mode labels meet 4.5:1 contrast");

        var directory = FindRepositoryDirectory();
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var theme = XDocument.Load(Path.Combine(directory.FullName, "src", "GearShift", "Themes", "Theme.xaml"));
        var checkbox = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute("TargetType") == "CheckBox"
                             && style.Attribute(xaml + "Key") is null);
        Assert(GetStyleValue(checkbox, "MinHeight") is { } checkboxMinHeight && double.Parse(checkboxMinHeight) >= 24,
            "Checkbox targets are at least 24 DIPs high");
        var checkboxTemplate = checkbox.Descendants(presentation + "Border")
            .First(border => (string?)border.Attribute(xaml + "Name") == "box");
        Assert(double.Parse((string)checkboxTemplate.Attribute("Width")!) >= 20
               && double.Parse((string)checkboxTemplate.Attribute("Height")!) >= 20,
            "Checkbox indicators are at least 20 DIPs square");

        var gpuSlider = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "GpuSlider");
        Assert(GetStyleValue(gpuSlider, "Height") is { } sliderHeight && double.Parse(sliderHeight) >= 24,
            "GPU sliders meet the 24-DIP target height");
        Assert(gpuSlider.Descendants(presentation + "Thumb")
                   .Any(thumb => double.Parse((string)thumb.Attribute("Width")!) >= 20
                                 && double.Parse((string)thumb.Attribute("Height")!) >= 20),
            "GPU slider thumbs are at least 20 DIPs square");

        var focusRing = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "FocusRing");
        Assert((string?)focusRing.Descendants(presentation + "Border").Single().Attribute("BorderBrush")
               == "{DynamicResource AccentTextBrush}",
            "Keyboard focus indicator uses the high-contrast accent");
        var textBox = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute("TargetType") == "TextBox"
                             && style.Attribute(xaml + "Key") is null);
        var comboBox = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute("TargetType") == "ComboBox"
                             && style.Attribute(xaml + "Key") is null);
        Assert(GetStyleValue(textBox, "BorderBrush") == "{DynamicResource ControlBorderBrush}"
               && GetStyleValue(comboBox, "BorderBrush") == "{DynamicResource ControlBorderBrush}",
            "Text and selection inputs have visible boundaries");
        var subTab = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "SubTabRadio");
        Assert(GetStyleValue(subTab, "FocusVisualStyle") == "{StaticResource FocusRing}",
            "Subtabs retain a visible keyboard focus indicator");
        var clearSearch = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "ClearSearchButton");
        Assert(GetStyleValue(clearSearch, "AutomationProperties.Name") == "{DynamicResource Str_Theme_ClearSearchTip}",
            "Clear-search icon buttons have an accessible name");
        var dangerButton = theme.Descendants(presentation + "Style")
            .Single(style => (string?)style.Attribute(xaml + "Key") == "DangerButton");
        Assert(GetStyleValue(dangerButton, "Foreground") == "{DynamicResource OnDangerBrush}",
            "Danger buttons use a foreground selected for contrast");

        var gpuView = XDocument.Load(Path.Combine(directory.FullName, "src", "GearShift", "Views", "GpuView.xaml"));
        var charts = gpuView.Descendants().Where(element => element.Name.LocalName is "CurveGraph" or "GpuLiveChart").ToArray();
        Assert(charts.Length == 3 && charts.All(chart => chart.Attribute("AutomationProperties.Name") is not null),
            "GPU charts have accessible names");
        foreach (var stringsFile in new[] { "Strings.en.xaml", "Strings.es.xaml" })
        {
            var strings = XDocument.Load(Path.Combine(directory.FullName, "src", "GearShift", "Themes", stringsFile));
            foreach (var key in new[] { "Str_Gpu_159", "Str_Gpu_160", "Str_Gpu_161" })
                Assert(strings.Descendants().Any(element => (string?)element.Attribute(xaml + "Key") == key),
                    $"{stringsFile} includes localized chart name {key}");
        }
    }

    private static void AssertControlBorderContrast(System.Windows.Media.Color background,
        System.Windows.Media.Color border, string label)
    {
        var visibleBorder = ThemeService.Blend(background, border, border.A / 255d);
        Assert(ThemeService.Contrast(visibleBorder, background) >= 3, label);
    }

    private static string? GetStyleValue(XElement style, string property) =>
        style.Elements().Where(element => element.Name.LocalName == "Setter")
            .SingleOrDefault(setter => (string?)setter.Attribute("Property") == property)
            ?.Attribute("Value")?.Value;

    private static DirectoryInfo FindRepositoryDirectory()
    {
        var directory = new DirectoryInfo(Environment.CurrentDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "src", "GearShift", "Views", "HomeView.xaml")))
            directory = directory.Parent;

        return directory ?? throw new InvalidOperationException("Catalog audit failed: repository root could not be located");
    }

    private static void AssertAutopilotApplyRequiresACompletedRecommendation()
    {
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var homeView = XDocument.Load(Path.Combine(FindRepositoryDirectory().FullName, "src", "GearShift", "Views", "HomeView.xaml"));
        var applyButton = homeView.Descendants(presentation + "Button")
            .Single(button => (string?)button.Attribute("Click") == "ApplyAutopilot_Click");
        Assert((string?)applyButton.Attribute("IsEnabled") == "{Binding CanApplyAutopilotRecommendation}",
            "Apply recommended is disabled until a recommendation exists and while work is running");
        Assert((string?)applyButton.Parent?.Attribute("Grid.Column") == "1",
            "Apply recommended remains in the Home card's second column");
    }

    private static void AssertGuidedSetupCoversThreeLevels()
    {
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var homeView = XDocument.Load(Path.Combine(FindRepositoryDirectory().FullName, "src", "GearShift", "Views", "HomeView.xaml"));
        var levels = homeView.Descendants(presentation + "RadioButton")
            .Where(radio => (string?)radio.Attribute("GroupName") == "SetupLevel")
            .Select(radio => (string?)radio.Attribute("CommandParameter"))
            .ToArray();
        Assert(levels.SequenceEqual(new[] { "Basico", "Gaming", "Avanzado" }),
            "Guided setup offers Daily, Gamer and Enthusiast levels");
        homeView.Descendants(presentation + "Button")
            .Single(button => (string?)button.Attribute("Click") == "ApplyQuickSetup_Click");
    }

    private static void AssertLanguageFilesHaveKeyParity()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var directory = FindRepositoryDirectory();
        string[] Keys(string file) => XDocument.Load(Path.Combine(directory.FullName, "src", "GearShift", "Themes", file))
            .Descendants()
            .Select(element => (string?)element.Attribute(xaml + "Key"))
            .Where(key => key is not null && key.StartsWith("Str_", StringComparison.Ordinal))
            .Select(key => key!)
            .ToArray();

        var spanish = Keys("Strings.es.xaml");
        var english = Keys("Strings.en.xaml");
        var missingInEn = spanish.Except(english).ToArray();
        var missingInEs = english.Except(spanish).ToArray();
        Assert(missingInEn.Length == 0 && missingInEs.Length == 0,
            $"Spanish and English string files define the same keys (missing EN: {string.Join(", ", missingInEn)}; missing ES: {string.Join(", ", missingInEs)})");
    }

    private static void AssertProfilesAreAudienceLabeledAndLocalized()
    {
        try
        {
            LocalizationService.SetLanguageCode("es");
            Assert(ProfileCatalog.All.Select(profile => profile.Kind).SequenceEqual(new[]
                { ProfileKind.Basico, ProfileKind.Portatil, ProfileKind.Gaming, ProfileKind.Avanzado }),
                "Profile enum values and catalog order remain unchanged");
            Assert(ProfileCatalog.Get(ProfileKind.Basico).Name == "Diario",
                "Daily profile has a clear Spanish name");
            Assert(ProfileCatalog.Get(ProfileKind.Basico).Description ==
                   "Para el uso diario: selección conservadora de privacidad y ajustes seguros recomendados.",
                "Daily profile has a clear Spanish description");
            Assert(ProfileCatalog.Get(ProfileKind.Gaming).Name == "Gaming"
                   && ProfileCatalog.Get(ProfileKind.Gaming).Description.StartsWith("Para gamers:", StringComparison.Ordinal),
                "Gaming profile identifies its audience in Spanish");
            Assert(ProfileCatalog.Get(ProfileKind.Avanzado).Name == "Entusiasta"
                   && ProfileCatalog.Get(ProfileKind.Avanzado).Description.StartsWith("Para entusiastas:", StringComparison.Ordinal),
                "Advanced profile identifies enthusiasts in Spanish");
            Assert(ProfileCatalog.Get(ProfileKind.Portatil).Name == "Portátil",
                "Laptop profile remains the hardware-specific variant");

            LocalizationService.SetLanguageCode("en");
            Assert(ProfileCatalog.Get(ProfileKind.Basico).Name == "Daily"
                   && ProfileCatalog.Get(ProfileKind.Basico).Description.StartsWith("For everyday use:", StringComparison.Ordinal),
                "Daily profile name and description are localized to English");
            Assert(ProfileCatalog.Get(ProfileKind.Gaming).Description.StartsWith("For gamers:", StringComparison.Ordinal),
                "Gaming audience description is localized to English");
            Assert(ProfileCatalog.Get(ProfileKind.Avanzado).Name == "Enthusiast"
                   && ProfileCatalog.Get(ProfileKind.Avanzado).Description.StartsWith("For enthusiasts:", StringComparison.Ordinal),
                "Enthusiast profile name and description are localized to English");
            Assert(ProfileCatalog.Get(ProfileKind.Portatil).Name == "Laptop",
                "Laptop hardware variant remains localized to English");
        }
        finally
        {
            LocalizationService.SetLanguageCode("es");
        }
    }

    private static void Assert(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Catalog audit failed: " + label);
    }
}
