using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Rendering;
using purrTTY.Display.Theming;
using TerminalKit.Model;
using float2 = Brutal.Numerics.float2;
using float3 = Brutal.Numerics.float3;

namespace purrTTY.GameMod.UI;

/// <summary>
///     The per-terminal theme window in the game's console style (MSC-PTH): pick a target terminal (any registered
///     2D window or in-world instance, defaulting to the focused one), then for a 2D window edit its appearance on
///     three tabs: LOOK (palette, font family and size, the three opacities), BEHAVIOUR (cursor, border, lock mode
///     and hot zone) and MANAGE (rename it, save or delete named themes). All edits apply to the <b>selected</b>
///     target and persist as the new-window defaults via the controller. An in-world target only takes a theme.
/// </summary>
public sealed class ThemeDialog
{
    private static readonly string[] TabNames = ["LOOK", "BEHAVIOUR", "MANAGE"];

    private static readonly (string Label, HotZonePlacement Placement)[] HotZonePlacements =
    {
        ("Top Left", HotZonePlacement.TopLeft),
        ("Top Center", HotZonePlacement.TopCenter),
        ("Top Right", HotZonePlacement.TopRight),
        ("Middle Left", HotZonePlacement.MiddleLeft),
        ("Middle Right", HotZonePlacement.MiddleRight),
        ("Bottom Left", HotZonePlacement.BottomLeft),
        ("Bottom Center", HotZonePlacement.BottomCenter),
        ("Bottom Right", HotZonePlacement.BottomRight),
    };

    private static readonly string[] HotZonePlacementLabels = HotZonePlacements.Select(p => p.Label).ToArray();

    private static readonly (string Label, CursorShape Shape)[] CursorStyles =
    {
        ("Block", CursorShape.Block),
        ("Bar", CursorShape.Bar),
        ("Underline", CursorShape.Underline),
    };

    private static readonly string[] CursorStyleLabels = CursorStyles.Select(c => c.Label).ToArray();

    private readonly GhosttyTerminalController _controller;
    private readonly ConsoleDialog _dialog = new("theme", "purrTTY.Theme", "THEME", "MSC-PTH", 30f, 40f, 0.30f, 0.10f);

    private readonly ImInputString _targetFilter = new(64);
    private readonly ImInputString _paletteFilter = new(64);
    private readonly ImInputString _fontFilter = new(64);
    private readonly ImInputString _deleteFilter = new(64);
    private readonly ImInputString _renameInput = new(64);
    private readonly ImInputString _saveNameInput = new(96);

    private string? _selectedName;
    private bool _targetIsWindow;
    private string? _renameError;
    private string? _saveError;
    private string? _status;
    private bool _hotZoneColorDirty;

    public ThemeDialog(GhosttyTerminalController controller) => _controller = controller;

    /// <summary>The dialog's shell (for <c>purrtty.dialogs</c>).</summary>
    internal ConsoleDialog Dialog => _dialog;

    /// <summary>Shows (and brings to front) the dialog window, targeting the focused terminal.</summary>
    public void RequestOpen()
    {
        _dialog.Open();
        _selectedName = _controller.FocusTarget?.Name ?? TerminalTargetRegistry.Focused?.Name;
        _renameError = null;
        _saveError = null;
        _status = null;
        _renameInput.Clear();
        _saveNameInput.Clear();
    }

    /// <summary>
    ///     Draws the dialog as a non-modal, movable window (the game stays interactive
    ///     behind it). A no-op while hidden.
    /// </summary>
    public void Render()
    {
        var target = _dialog.Visible ? ResolveTarget() : null;
        _dialog.ContextTag = target?.Name;
        if (!_dialog.Begin())
        {
            return;
        }

        string? footer = null;
        try
        {
            if (target == null)
            {
                ConsoleUi.Hint("No terminal is open. Open a terminal, then reopen this window.");
            }
            else
            {
                bool isWindow = target is TerminalWindow;
                if (isWindow != _targetIsWindow)
                {
                    _targetIsWindow = isWindow;
                    _dialog.Refit();
                }

                DrawTarget(target);
                if (target is TerminalWindow window)
                {
                    _dialog.DrawTabs(TabNames);
                    switch (_dialog.Tab)
                    {
                        case 1: DrawBehaviour(window); break;
                        case 2: DrawManage(target, window); break;
                        default: DrawLook(window); break;
                    }

                    footer = "Also the default for new windows";
                }
                else
                {
                    ConsoleUi.Section("Theme");
                    DrawPaletteApply(target);
                    footer = "Applies to this in-world terminal";
                }
            }
        }
        finally
        {
            _dialog.EndBody();
        }

        _dialog.Footer(_status ?? footer);
        _dialog.End();
    }

    private INamedTerminal? ResolveTarget()
    {
        var selected = _selectedName != null ? TerminalTargetRegistry.Resolve(_selectedName) : null;
        if (selected == null)
        {
            var all = TerminalTargetRegistry.All;
            selected = _controller.FocusTarget ?? TerminalTargetRegistry.Focused ?? (all.Count > 0 ? all[0] : null);
            _selectedName = selected?.Name;
        }

        return selected;
    }

    private void DrawTarget(INamedTerminal target)
    {
        var items = new List<(string Key, string Label)>();
        var all = TerminalTargetRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            string star = t.HasFocus ? "  (focused)" : string.Empty;
            items.Add((t.Name, $"{t.Name}  ({KindLabel(t.Kind)}){star}"));
        }

        if (ConsoleForms.FilterComboRow("Terminal", "theme-target", $"{target.Name}  ({KindLabel(target.Kind)})",
                _targetFilter, items, out string? picked, "The terminal these settings change.") && picked != null)
        {
            _selectedName = picked;
            _status = null;
        }

        _dialog.Track("Target", ConsoleForms.LastControl.Min, ConsoleForms.LastControl.Max);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Use Focused Terminal", ConsoleUi.FullWidth, id: "theme-use-focused"))
        {
            _selectedName = _controller.FocusTarget?.Name ?? TerminalTargetRegistry.Focused?.Name;
            _status = null;
        }

        _dialog.TrackLast("UseFocused");
        ConsoleUi.Gap();
        ConsoleUi.Gap();
    }

    // ---- LOOK: palette, font, opacity ----

    private void DrawLook(TerminalWindow window)
    {
        ConsoleUi.Section("Colours", first: true);
        if (ConsoleForms.FilterComboRow("Palette", "theme-palette", window.Settings.ThemeName, _paletteFilter,
                BuildThemeItems(), out string? pickedTheme)
            && pickedTheme != null
            && _controller.Catalog.Find(pickedTheme) is { } def)
        {
            window.ApplyTheme(def);
            _controller.PersistDisplayDefaults(window);
        }

        _dialog.Track("Palette", ConsoleForms.LastControl.Min, ConsoleForms.LastControl.Max);

        ConsoleUi.Section("Font");
        var families = new List<(string Key, string Label)>();
        foreach (var family in PurrTTYFontManager.GetAvailableFontFamilies())
        {
            families.Add((family, family));
        }

        if (ConsoleForms.FilterComboRow("Family", "theme-font", window.Settings.FontFamily, _fontFilter, families,
                out string? pickedFont) && pickedFont != null)
        {
            window.Settings.FontFamily = pickedFont;
            _controller.PersistDisplayDefaults(window);
        }

        int fontSize = (int)window.Settings.FontSize;
        if (ConsoleUi.DragIntRow("Size", "theme-font-size", ref fontSize, 4, 72, 0.25f, " px",
                "Drag, or double-click to type a size."))
        {
            window.Settings.FontSize = Math.Clamp(fontSize, 4, 72);
        }

        if (ConsoleUi.LastReleased)
        {
            _controller.PersistDisplayDefaults(window);
        }

        _dialog.TrackLast("FontSize");

        ConsoleUi.Section("Opacity");
        OpacityRow(window, "Text", "theme-fg-opacity", "The characters.",
            static s => s.ForegroundOpacity, static (s, v) => s.ForegroundOpacity = v);
        OpacityRow(window, "Background", "theme-bg-opacity", "The window behind the text: lower shows the game through it.",
            static s => s.BackgroundOpacity, static (s, v) => s.BackgroundOpacity = v);
        OpacityRow(window, "Cell Background", "theme-cellbg-opacity", "Cells that programs give their own background colour.",
            static s => s.CellBackgroundOpacity, static (s, v) => s.CellBackgroundOpacity = v);
    }

    // ---- BEHAVIOUR: cursor, border, lock mode ----

    private void DrawBehaviour(TerminalWindow window)
    {
        var settings = window.Settings;

        ConsoleUi.Section("Cursor", first: true);
        int styleIndex = settings.CursorStyle switch
        {
            CursorShape.Bar => 1,
            CursorShape.Underline => 2,
            _ => 0,
        };

        if (ConsoleUi.ComboRow("Style", "theme-cursor-style", CursorStyleLabels, ref styleIndex))
        {
            window.SetCursorStyle(CursorStyles[styleIndex].Shape, settings.CursorBlink);
            _controller.PersistDisplayDefaults(window);
        }

        bool blink = settings.CursorBlink;
        if (ConsoleUi.CheckboxRow("Blink", "theme-cursor-blink", ref blink))
        {
            window.SetCursorStyle(settings.CursorStyle, blink);
            _controller.PersistDisplayDefaults(window);
        }

        ConsoleUi.Section("Border");
        bool onFocus = settings.BorderOnFocus;
        if (ConsoleUi.CheckboxRow("When Focused", "theme-border-focus", ref onFocus))
        {
            settings.BorderOnFocus = onFocus;
            _controller.PersistDisplayDefaults(window);
        }

        bool onHover = settings.BorderOnHover;
        if (ConsoleUi.CheckboxRow("When Hovered", "theme-border-hover", ref onHover))
        {
            settings.BorderOnHover = onHover;
            _controller.PersistDisplayDefaults(window);
        }

        OpacityRow(window, "Opacity", "theme-border-opacity", null,
            static s => s.BorderOpacity, static (s, v) => s.BorderOpacity = v);

        ConsoleUi.Section("Lock Mode");
        bool lockMode = settings.LockMode;
        if (ConsoleUi.CheckboxRow("Click-Through", "theme-lock", ref lockMode,
                "While unfocused the mouse passes through to the game. Refocus with the hot zone, this window or the hot key."))
        {
            settings.LockMode = lockMode;
            _controller.PersistDisplayDefaults(window);
        }

        bool hotZone = settings.HotZoneEnabled;
        if (ConsoleUi.CheckboxRow("Hot Zone", "theme-hotzone", ref hotZone, "A corner patch that focuses the window."))
        {
            settings.HotZoneEnabled = hotZone;
            _controller.PersistDisplayDefaults(window);
        }

        if (!hotZone)
        {
            ImGui.BeginDisabled();
        }

        int placementIndex = Math.Max(0, Array.FindIndex(HotZonePlacements, p => p.Placement == settings.HotZonePlacement));
        if (ConsoleUi.ComboRow("Position", "theme-hotzone-pos", HotZonePlacementLabels, ref placementIndex))
        {
            settings.HotZonePlacement = HotZonePlacements[placementIndex].Placement;
            _controller.PersistDisplayDefaults(window);
        }

        HotZoneSizeRow(window, "Width", "theme-hotzone-w", static s => s.HotZoneWidth, static (s, v) => s.HotZoneWidth = v);
        HotZoneSizeRow(window, "Height", "theme-hotzone-h", static s => s.HotZoneHeight, static (s, v) => s.HotZoneHeight = v);

        var zoneColor = settings.HotZoneColor;
        var rgb = new float3(zoneColor.R / 255f, zoneColor.G / 255f, zoneColor.B / 255f);
        if (ConsoleUi.ColorRow("Colour", "theme-hotzone-color", ref rgb))
        {
            settings.HotZoneColor = new RgbaColor(
                (byte)Math.Clamp(rgb.X * 255f, 0f, 255f),
                (byte)Math.Clamp(rgb.Y * 255f, 0f, 255f),
                (byte)Math.Clamp(rgb.Z * 255f, 0f, 255f));
            _hotZoneColorDirty = true;
        }

        // The swatch picker is a popup, so the item never reports deactivated-after-
        // edit; persist once the mouse is released (the open popup keeps this drawing).
        if (_hotZoneColorDirty && !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _hotZoneColorDirty = false;
            _controller.PersistDisplayDefaults(window);
        }

        OpacityRow(window, "Opacity", "theme-hotzone-opacity", null,
            static s => s.HotZoneOpacity, static (s, v) => s.HotZoneOpacity = v);
        OpacityRow(window, "Hover Opacity", "theme-hotzone-hover-opacity", null,
            static s => s.HotZoneHoverOpacity, static (s, v) => s.HotZoneHoverOpacity = v);

        if (!hotZone)
        {
            ImGui.EndDisabled();
        }
    }

    // ---- MANAGE: rename, saved themes ----

    private void DrawManage(INamedTerminal target, TerminalWindow window)
    {
        ConsoleUi.Section("Name", first: true);
        bool enter = ConsoleUi.TextRow("Rename To", "theme-rename", _renameInput, null, ImGuiInputTextFlags.EnterReturnsTrue);
        _dialog.TrackLast("RenameInput");
        ConsoleUi.Gap();
        bool canRename = _renameInput.ToString().Trim().Length > 0;
        if (!canRename)
        {
            ImGui.BeginDisabled();
        }

        if ((ConsoleUi.Button("Rename", ConsoleUi.FullWidth, id: "theme-rename-btn") || enter) && canRename)
        {
            string newName = _renameInput.ToString().Trim();
            if (target.TryRename(newName))
            {
                _selectedName = target.Name;
                _renameInput.Clear();
                _renameError = null;
                _status = $"Renamed to '{newName}'.";
            }
            else
            {
                _renameError = $"The name '{newName}' is already taken.";
            }
        }

        _dialog.TrackLast("Rename");
        if (!canRename)
        {
            ImGui.EndDisabled();
        }

        if (!string.IsNullOrEmpty(_renameError))
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning(_renameError);
        }

        ConsoleUi.Section("Saved Themes");
        ConsoleUi.TextRow("Save As", "theme-save-as", _saveNameInput, "A name for this window's current look.");
        _dialog.TrackLast("SaveAs");
        string saveName = _saveNameInput.ToString().Trim();
        bool canSave = saveName.Length > 0;
        ConsoleUi.Gap();
        if (!canSave)
        {
            ImGui.BeginDisabled();
        }

        if (ConsoleUi.Button("Save Current Look", ConsoleUi.FullWidth, ConsoleButton.Primary, "theme-save") && canSave)
        {
            try
            {
                var saved = _controller.Catalog.SaveUserTheme(window.SnapshotAsTheme(saveName));
                window.Settings.ThemeName = saved.Name;
                _controller.PersistDisplayDefaults(window);
                _saveNameInput.Clear();
                _saveError = null;
                _status = $"Saved theme '{saved.Name}'.";
            }
            catch (Exception ex)
            {
                _saveError = $"Save failed: {ex.Message}";
            }
        }

        _dialog.TrackLast("Save");
        if (!canSave)
        {
            ImGui.EndDisabled();
        }

        if (canSave && _controller.Catalog.UserThemeExists(saveName))
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning($"Overwrites the saved theme '{saveName}'.");
        }

        if (_controller.Catalog.UserThemes.Count > 0)
        {
            ConsoleUi.Gap();
            var delItems = new List<(string Key, string Label)>();
            foreach (var theme in _controller.Catalog.UserThemes)
            {
                delItems.Add((theme.Name, theme.Name));
            }

            if (ConsoleForms.FilterComboRow("Delete", "theme-delete", "Pick a saved theme...", _deleteFilter, delItems,
                    out string? delName, "Deletes the saved theme file. Windows using it keep their colours.") && delName != null)
            {
                try
                {
                    _controller.Catalog.DeleteUserTheme(delName);
                    _saveError = null;
                    _status = $"Deleted theme '{delName}'.";
                }
                catch (Exception ex)
                {
                    _saveError = $"Delete failed: {ex.Message}";
                }
            }
        }

        if (!string.IsNullOrEmpty(_saveError))
        {
            ConsoleUi.Gap();
            ConsoleUi.Error(_saveError);
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reload Theme Files", ConsoleUi.FullWidth, id: "theme-refresh"))
        {
            _controller.Catalog.Refresh();
            _status = "Theme files reloaded.";
        }

        ConsoleWidgets.ItemTooltip("Picks up theme files added or changed outside the game.");
    }

    private void DrawPaletteApply(INamedTerminal target)
    {
        if (ConsoleForms.FilterComboRow("Apply", "theme-apply", "Pick a theme...", _paletteFilter, BuildThemeItems(),
                out string? picked)
            && picked != null
            && _controller.Catalog.Find(picked) is { } def)
        {
            target.ApplyTheme(def);
            _status = $"Applied '{picked}'.";
        }
    }

    private List<(string Key, string Label)> BuildThemeItems()
    {
        var items = new List<(string Key, string Label)>();
        foreach (var theme in _controller.Catalog.UserThemes)
        {
            items.Add((theme.Name, $"{theme.Name}  (saved)"));
        }

        foreach (var theme in _controller.Catalog.BuiltInThemes)
        {
            items.Add((theme.Name, theme.Name));
        }

        return items;
    }

    // A percent slider over a 0-1 setting; persisted when the drag ends.
    private void OpacityRow(
        TerminalWindow window,
        string label,
        string id,
        string? tip,
        Func<TerminalWindowSettings, float> get,
        Action<TerminalWindowSettings, float> set)
    {
        float value = get(window.Settings);
        if (ConsoleUi.PercentRow(label, id, ref value, tip))
        {
            set(window.Settings, value);
        }

        if (ConsoleUi.LastReleased)
        {
            _controller.PersistDisplayDefaults(window);
        }
    }

    private void HotZoneSizeRow(
        TerminalWindow window,
        string label,
        string id,
        Func<TerminalWindowSettings, float> get,
        Action<TerminalWindowSettings, float> set)
    {
        int min = (int)TerminalWindow.MinHotZoneSize;
        int max = (int)TerminalWindow.MaxHotZoneSize;
        int pixels = (int)MathF.Round(get(window.Settings));
        if (ConsoleUi.DragIntRow(label, id, ref pixels, min, max, 1f, " px"))
        {
            set(window.Settings, Math.Clamp(pixels, min, max));
        }

        if (ConsoleUi.LastReleased)
        {
            _controller.PersistDisplayDefaults(window);
        }
    }

    private static string KindLabel(TerminalKind kind) => kind == TerminalKind.InWorld ? "in-world" : "window";
}
