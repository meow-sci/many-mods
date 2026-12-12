using System;
using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.SkittlesLib;

/// <summary>
/// Themes for ImGui windows. KSA's console windows (the Toolbox among them) have a style of their own, pushed over the
/// theme while they are drawn. So nothing here touches the theme from inside a window: what a button asks for waits in
/// <see cref="_pending"/> until <see cref="RenderFloatingWindows"/>, where no style is pushed. Otherwise the window's
/// pops would put old values back over the new theme, and a save would store the console's colours.
/// </summary>
public sealed partial class SkittlesSubmod : ISubmod
{
    public string Name => "Skittles - UI Themes";
    public string Tooltip => "Recolours and reshapes ImGui windows, the ones without the console look.";

    private ThemeManager _themeManager = null!;
    private ThemeEditor _editor = null!;
    private readonly ConsoleFilterCombo _themePicker = new("skittles-theme");
    private readonly PresetDialogs _dialogs = new("skittles");
    private Action? _pending;

    public void Initialize()
    {
        _themeManager = new ThemeManager();
        _themeManager.Initialize();
        _editor = new ThemeEditor(_themeManager, AskSaveAs, Save);
    }

    public void Update(double dt) { }

    public void RenderContent()
    {
        ConsoleUi.Section("Theme", first: true);
        var themes = _themeManager.AvailableThemes;
        int active = _sceneThemeRestored ? -1 : themes.FindIndex(t => t.Name == _themeManager.ActiveThemeName);
        if (_themePicker.Row("Theme", themes, static t => t.Name, active, out int picked,
                _sceneThemeRestored ? "From the saved game" : "Game Default"))
        {
            string name = themes[picked].Name;
            _pending = () => Apply(name);
        }

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        bool editing = _editor.Visible;
        if (ConsoleUi.Button(editing ? "CLOSE EDITOR" : "EDIT...", width, editing ? ConsoleButton.Normal : ConsoleButton.Primary, "skittles-edit"))
            _editor.Toggle();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DELETE...", width, ConsoleButton.Danger, "skittles-delete", active >= 0 && !themes[active].IsBuiltIn))
        {
            string name = themes[active].Name;
            _dialogs.AskDelete("DELETE THEME", name, () =>
            {
                _pending = () => { _themeManager.DeleteTheme(name); _editor.Reload(); };
                return null;
            });
        }
    }

    public void RenderFloatingWindows()
    {
        if (_pending is { } pending)
        {
            _pending = null;
            pending();
        }
        _editor.Render();
        _dialogs.Render();
    }

    public void Dispose()
    {
        _themeManager?.RestoreDefaults();
    }

    private void Apply(string name)
    {
        _themeManager.ApplyTheme(name);
        _sceneThemeRestored = false;
        _editor.Reload();
    }

    private void Save(string name) => _pending = () =>
    {
        _themeManager.SaveCurrentAsTheme(name);
        _sceneThemeRestored = false;
    };

    private void AskSaveAs() => _dialogs.AskName("SAVE THEME", "SAVE",
        name => _themeManager.AvailableThemes.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)),
        name =>
        {
            Save(name);
            return null;
        });
}
