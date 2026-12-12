using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Layouts;
using purrTTY.GameMod.UI;

namespace purrTTY.GameMod.Layouts.UI;

/// <summary>
///     The Layouts window in the game's console style (MSC-PLY): the saved layouts, each with Load, Edit, Tear Down
///     and Delete; "Save Current" to capture the live terminals; and an editor for a saved layout (rename it, and per
///     terminal: rename, retheme, set the startup command, grid, anchor or geometry, or remove it). Nothing is applied
///     until the player asks; results show in the footer.
/// </summary>
public sealed class LayoutManagerUI
{
    private readonly LayoutManager _manager;
    private readonly ConsoleDialog _dialog = new("layouts", "purrTTY.Layouts", "LAYOUTS", "MSC-PLY", 30f, 36f, 0.34f, 0.12f);

    // "Save current as…" form.
    private readonly ImInputString _saveName = new(64);
    private readonly ImInputString _saveDescription = new(256);

    // Result line in the footer after a load, save or delete.
    private string? _banner;
    private bool _bannerWarn;

    // Edit mode: a loaded layout draft + which entry's form is open.
    private TerminalLayout? _editLayout;
    private string _editOriginalName = "";
    private string? _editError;
    private int _editingEntryIndex = -1;

    private readonly ImInputString _editLayoutName = new(64);
    private readonly ImInputString _editLayoutDesc = new(256);
    private readonly ImInputString _entryName = new(64);
    private readonly ImInputString _entryStartup = new(512);
    private readonly ImInputString _entryVehicle = new(64);
    private readonly ImInputString _entryPart = new(64);
    private readonly ImInputString _entrySubPart = new(64);
    private readonly ImInputString _themeFilter = new(64);

    public LayoutManagerUI(LayoutManager manager) => _manager = manager;

    /// <summary>The dialog's shell (for <c>purrtty.dialogs</c>).</summary>
    internal ConsoleDialog Dialog => _dialog;

    /// <summary>Shows (and brings to front) the dialog from the menu.</summary>
    public void RequestOpen()
    {
        _dialog.Open();
        _editLayout = null;
        _editingEntryIndex = -1;
        _editError = null;
    }

    /// <summary>Draws the dialog every frame from the main context; a no-op while hidden.</summary>
    public void Draw()
    {
        _dialog.ContextTag = _editLayout != null ? _editOriginalName : null;
        if (!_dialog.Begin())
        {
            return;
        }

        try
        {
            if (_editLayout != null)
            {
                DrawEditView();
            }
            else
            {
                DrawListView();
            }
        }
        finally
        {
            _dialog.EndBody();
        }

        _dialog.Footer(_banner ?? (_editLayout != null ? "Edits the saved file only" : null), _bannerWarn);
        _dialog.End();
    }

    // ---- List view: saved layouts + save-current ----

    private void DrawListView()
    {
        var names = _manager.Catalog.All();
        ConsoleUi.Section($"Saved Layouts ({names.Count})", first: true);

        if (names.Count == 0)
        {
            ConsoleUi.Hint("None yet. Set up some terminals, then save them below.");
        }

        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            bool loaded = _manager.IsLoaded(name);
            if (i > 0)
            {
                ConsoleUi.Gap();
            }

            ConsoleUi.Readout(name, loaded ? "loaded" : "saved");
            float column = ConsoleUi.ButtonColumn(4);
            if (ConsoleUi.Button("Load", column, ConsoleButton.Primary, $"layout-load-{i}"))
            {
                SetBanner(_manager.Apply(name));
            }

            _dialog.TrackLast($"Load{i}");
            _dialog.TrackLast("Load_" + PointKey(name)); // by name too, for scenarios
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("Edit", column, id: $"layout-edit-{i}"))
            {
                BeginEdit(name);
                return; // switched to edit view
            }

            _dialog.TrackLast($"Edit{i}");
            ConsoleUi.SameLine();
            if (!loaded)
            {
                ImGui.BeginDisabled();
            }

            if (ConsoleUi.Button("Tear Down", column, ConsoleButton.Danger, $"layout-teardown-{i}") && loaded)
            {
                int removed = _manager.TeardownSet(name);
                _banner = $"Closed {removed} terminal(s) of '{name}'.";
                _bannerWarn = false;
            }

            _dialog.TrackLast($"TearDown{i}");
            ConsoleWidgets.ItemTooltip("Closes the terminals this layout opened.");
            if (!loaded)
            {
                ImGui.EndDisabled();
            }

            ConsoleUi.SameLine();
            bool delete = ConsoleUi.Button("Delete", column, ConsoleButton.Danger, $"layout-delete-{i}");
            _dialog.TrackLast($"Delete{i}");
            _dialog.TrackLast("Delete_" + PointKey(name));
            if (delete)
            {
                _manager.Catalog.Delete(name);
                _banner = $"Deleted layout '{name}'." + (loaded ? " Its terminals stay open." : string.Empty);
                _bannerWarn = false;
                break; // names list changed
            }

            ConsoleWidgets.ItemTooltip("Deletes the saved file. Open terminals stay open.");
        }

        ConsoleUi.Section("Save Current");
        ConsoleUi.TextRow("Name", "layout-save-name", _saveName);
        _dialog.TrackLast("SaveName");
        ConsoleUi.TextRow("Description", "layout-save-desc", _saveDescription);

        string saveName = _saveName.ToString().Trim();
        bool canSave = saveName.Length > 0;
        ConsoleUi.Gap();
        if (!canSave)
        {
            ImGui.BeginDisabled();
        }

        if (ConsoleUi.Button("Save Open Terminals", ConsoleUi.FullWidth, ConsoleButton.Primary, "layout-save") && canSave)
        {
            bool overwrite = _manager.Catalog.Exists(saveName);
            _manager.CaptureCurrentAs(saveName, _saveDescription.ToString());
            _banner = overwrite ? $"Updated layout '{saveName}'." : $"Saved layout '{saveName}'.";
            _bannerWarn = false;
            _saveName.Clear();
            _saveDescription.Clear();
            _dialog.Refit();
        }

        _dialog.TrackLast("Save");
        if (!canSave)
        {
            ImGui.EndDisabled();
        }

        if (canSave && _manager.Catalog.Exists(saveName))
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning($"Overwrites the layout '{saveName}'.");
        }
    }

    private void SetBanner(LayoutApplyResult result)
    {
        _bannerWarn = result.Skipped.Count > 0;
        _banner = result.Skipped.Count > 0
            ? $"Opened {result.Created}, skipped {result.Skipped.Count} (see log)."
            : $"Opened {result.Created} terminal(s).";
    }

    // ---- Edit view: a saved layout's header + entries ----

    private void BeginEdit(string name)
    {
        var layout = _manager.Catalog.Load(name);
        if (layout is null)
        {
            _banner = $"Could not load layout '{name}'.";
            _bannerWarn = true;
            return;
        }

        _editLayout = layout;
        _editOriginalName = name;
        _editLayoutName.SetValue(layout.Header.Name);
        _editLayoutDesc.SetValue(layout.Header.Description ?? string.Empty);
        _editingEntryIndex = -1;
        _editError = null;
        _dialog.Refit();
    }

    private void DrawEditView()
    {
        var layout = _editLayout!;
        ConsoleUi.Section("Layout", first: true);
        ConsoleUi.TextRow("Name", "layout-edit-name", _editLayoutName);
        ConsoleUi.TextRow("Description", "layout-edit-desc", _editLayoutDesc);

        ConsoleUi.Section($"Terminals ({layout.Terminals.Count})");
        for (int i = 0; i < layout.Terminals.Count; i++)
        {
            var entry = layout.Terminals[i];
            if (i > 0)
            {
                ConsoleUi.Gap();
            }

            string kind = entry.Kind == TerminalKind.InWorld ? "in-world" : "window";
            ConsoleUi.Readout(entry.Name, kind);
            float column = ConsoleUi.ButtonColumn(2);
            bool editing = _editingEntryIndex == i;
            if (ConsoleUi.Button(editing ? "Done" : "Edit", column, editing ? ConsoleButton.Primary : ConsoleButton.Normal,
                    $"layout-entry-edit-{i}"))
            {
                if (editing)
                {
                    ApplyEntryEdit(entry);
                }
                else
                {
                    BeginEntryEdit(i);
                }

                _dialog.Refit();
            }

            ConsoleUi.SameLine();
            if (ConsoleUi.Button("Remove", column, ConsoleButton.Danger, $"layout-entry-remove-{i}"))
            {
                layout.Terminals.RemoveAt(i);
                _editingEntryIndex = -1;
                _editError = null;
                _dialog.Refit();
                break; // list changed
            }

            if (_editingEntryIndex == i)
            {
                DrawEntryForm(entry);
            }
        }

        if (_editError != null)
        {
            ConsoleUi.Gap();
            ConsoleUi.Error(_editError);
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        ConsoleUi.Gap();
        float half = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Save Layout", half, ConsoleButton.Primary, "layout-edit-save"))
        {
            SaveEdit();
        }

        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Cancel", half, id: "layout-edit-cancel"))
        {
            _editLayout = null;
            _editingEntryIndex = -1;
            _editError = null;
            _dialog.Refit();
        }
    }

    private void BeginEntryEdit(int index)
    {
        _editingEntryIndex = index;
        var e = _editLayout!.Terminals[index];
        _entryName.SetValue(e.Name);
        _entryStartup.SetValue(e.Shell.StartupCommand ?? string.Empty);
        _entryVehicle.SetValue(e.VehicleId ?? string.Empty);
        _entryPart.SetValue(e.PartId ?? string.Empty);
        _entrySubPart.SetValue(e.SubPartId ?? string.Empty);
        _editError = null;
    }

    private void DrawEntryForm(TerminalEntry e)
    {
        ConsoleUi.Gap();
        ConsoleUi.TextRow("Name", "layout-entry-name", _entryName);

        string? theme = e.Theme;
        if (DrawThemePicker("layout-entry-theme", ref theme))
        {
            e.Theme = theme;
        }

        ConsoleUi.TextRow("Startup Command", "layout-entry-startup", _entryStartup, "Typed into the shell once it starts.");

        if (e.Kind == TerminalKind.InWorld)
        {
            int cols = e.Cols ?? 100;
            if (ConsoleUi.DragIntRow("Columns", "layout-entry-cols", ref cols, 8, 400, 0.5f))
            {
                e.Cols = cols;
            }

            int rows = e.Rows ?? 30;
            if (ConsoleUi.DragIntRow("Rows", "layout-entry-rows", ref rows, 4, 200, 0.5f))
            {
                e.Rows = rows;
            }

            ConsoleUi.TextRow("Vehicle", "layout-entry-vehicle", _entryVehicle, "Empty: the controlled vehicle.");
            ConsoleUi.TextRow("Part", "layout-entry-part", _entryPart);
            ConsoleUi.TextRow("Sub-Part", "layout-entry-subpart", _entrySubPart);
            ConsoleUi.Gap();
            ConsoleUi.Hint("Tune offset, rotation and size live in In-World Terminals, then save the layout again.");
        }
        else
        {
            DragRow("Left", "layout-entry-x", e.PosX ?? 0f, v => e.PosX = v, 0f, 8000f);
            DragRow("Top", "layout-entry-y", e.PosY ?? 0f, v => e.PosY = v, 0f, 8000f);
            DragRow("Width", "layout-entry-w", e.Width ?? 880f, v => e.Width = v, 80f, 8000f);
            DragRow("Height", "layout-entry-h", e.Height ?? 520f, v => e.Height = v, 60f, 8000f);
        }

        ConsoleUi.Gap();
    }

    private void ApplyEntryEdit(TerminalEntry e)
    {
        string newName = _entryName.ToString().Trim();
        if (newName.Length == 0)
        {
            _editError = "Terminal name cannot be blank.";
            return;
        }

        // Enforce uniqueness within the layout (a duplicate would collide-skip on load).
        for (int i = 0; i < _editLayout!.Terminals.Count; i++)
        {
            if (i != _editingEntryIndex
                && _editLayout.Terminals[i].Name.Equals(newName, StringComparison.OrdinalIgnoreCase))
            {
                _editError = $"Another terminal in this layout is named '{newName}'.";
                return;
            }
        }

        e.Name = newName;
        e.Shell.StartupCommand = NullIfEmpty(_entryStartup.ToString());
        if (e.Kind == TerminalKind.InWorld)
        {
            e.VehicleId = _entryVehicle.ToString().Trim();
            e.PartId = _entryPart.ToString().Trim();
            e.SubPartId = _entrySubPart.ToString().Trim();
        }

        _editError = null;
        _editingEntryIndex = -1;
    }

    private void SaveEdit()
    {
        var layout = _editLayout!;
        string newName = _editLayoutName.ToString().Trim();
        if (newName.Length == 0)
        {
            _editError = "Layout name cannot be blank.";
            return;
        }

        // Renaming onto a different existing layout would clobber it.
        if (!newName.Equals(_editOriginalName, StringComparison.OrdinalIgnoreCase) && _manager.Catalog.Exists(newName))
        {
            _editError = $"A layout named '{newName}' already exists.";
            return;
        }

        layout.Header.Name = newName;
        layout.Header.Description = NullIfEmpty(_editLayoutDesc.ToString());
        _manager.Catalog.Save(layout);

        if (!newName.Equals(_editOriginalName, StringComparison.OrdinalIgnoreCase))
        {
            _manager.Catalog.Delete(_editOriginalName);
        }

        _banner = $"Saved layout '{newName}'.";
        _bannerWarn = false;
        _dialog.Refit();
        _editLayout = null;
        _editingEntryIndex = -1;
        _editError = null;
    }

    private bool DrawThemePicker(string id, ref string? selected)
    {
        var items = new List<(string Key, string Label)>();
        foreach (var theme in _manager.Themes.UserThemes)
        {
            items.Add((theme.Name, $"{theme.Name}  (saved)"));
        }

        foreach (var theme in _manager.Themes.BuiltInThemes)
        {
            items.Add((theme.Name, theme.Name));
        }

        if (ConsoleForms.FilterComboRow("Theme", id, selected ?? "(default)", _themeFilter, items, out string? picked) && picked != null)
        {
            selected = picked;
            return true;
        }

        return false;
    }

    private static void DragRow(string label, string id, float value, Action<float> set, float min, float max)
    {
        float v = value;
        if (ConsoleUi.DragFloatRow(label, id, ref v, min, max, 1f, "%.0f", v.ToString("0") + " px"))
        {
            set(v);
        }
    }

    private static string? NullIfEmpty(string value)
    {
        value = value.Trim();
        return value.Length == 0 ? null : value;
    }

    // A layout name as a harness path member: letters and digits only.
    private static string PointKey(string name) => new(name.Where(char.IsLetterOrDigit).ToArray());
}
