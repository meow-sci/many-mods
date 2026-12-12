using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.Unscience;

/// <summary>
/// The Unscience Toolbox (F11, Mods &gt; Unscience &gt; Toolbox) in the game's console style: a searchable rail with every
/// feature on the left, the open feature's page on the right, scene-save status in the footer. The rail's last entry,
/// pinned under the list, is the Toolbox's own page: scene saves, window options, and which features the rail lists.
/// </summary>
internal sealed class ToolboxWindow
{
    internal const string Id = "unscience-toolbox";
    internal const string SettingsPage = "Toolbox";

    private readonly IReadOnlyList<ISubmod> _submods;
    private readonly UnscienceSaves _saves;
    private readonly Func<ISubmod, Mod.SubmodErrors> _errorsOf;
    private readonly Action<ISubmod, Exception?> _rendered;
    private readonly Action _saveNow;

    private readonly ImInputString _search = new(64);
    private readonly Dictionary<string, bool> _visibility;
    private readonly List<ISubmod> _listed = new();
    private string[] _labels = Array.Empty<string>();
    private bool[] _marks = Array.Empty<bool>();
    private string _listKey = "\0";
    private string _selected;
    private bool _scrollRail = true;
    private int _tour = -1;

    /// <summary>The name of the open feature, or <see cref="SettingsPage"/>.</summary>
    public string Selected => _selected;
    public IReadOnlyDictionary<string, bool> Visibility => _visibility;
    public bool IsListed(ISubmod submod) => _visibility.GetValueOrDefault(submod.Name, true);
    public bool Touring => _tour >= 0;

    public ToolboxWindow(IReadOnlyList<ISubmod> submods, UnscienceSaves saves, Func<ISubmod, Mod.SubmodErrors> errorsOf,
        Action<ISubmod, Exception?> rendered, Action saveNow, IReadOnlyDictionary<string, bool> visibility, string? selected)
    {
        _submods = submods;
        _saves = saves;
        _errorsOf = errorsOf;
        _rendered = rendered;
        _saveNow = saveNow;
        _visibility = submods.ToDictionary(s => s.Name, s => visibility.GetValueOrDefault(s.Name, true));
        _selected = selected != null && Find(selected) != null ? selected : submods.Count > 0 ? submods[0].Name : SettingsPage;
    }

    // ------------------------------------------------------------------ what the harness drives

    /// <summary>Opens the page whose feature name starts with <paramref name="name"/> (or the Toolbox page).</summary>
    public void Select(string name)
    {
        string page = name.Equals(SettingsPage, StringComparison.OrdinalIgnoreCase) ? SettingsPage
            : _submods.FirstOrDefault(s => s.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))?.Name
              ?? throw new ArgumentException($"no feature starts with '{name}'");
        _selected = page;
        _scrollRail = true;
        _search.Clear();
    }

    public void ShowAll(bool shown)
    {
        foreach (var submod in _submods) _visibility[submod.Name] = shown;
    }

    /// <summary>Opens every listed feature's page, one a frame, then returns to the page that was open.</summary>
    public void Tour() => _tour = 0;

    // ------------------------------------------------------------------ drawing

    public void Render(ref bool visible)
    {
        string? back = null;
        if (_tour >= 0)
        {
            while (_tour < _submods.Count && !IsListed(_submods[_tour])) _tour++;
            if (_tour >= _submods.Count) _tour = -1;
            else (back, _selected) = (_selected, _submods[_tour++].Name);
        }
        Window(ref visible);
        if (back != null) _selected = back;
    }

    private void Window(ref bool visible)
    {
        if (UnscienceState.WindowPlace is { } place)
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + place.Position, ImGuiCond.FirstUseEver);
        else
            ConsoleUi.PlaceFirstUse(0.03f, 0.08f, float2.Zero);
        var size = UnscienceState.WindowPlace?.Size ?? ConsoleUi.InitialSize(60f, 50f);
        if (!ConsoleStyle.BeginWindow(Id, "UNSCIENCE TOOLBOX", SubmodWindow.Signature, ref visible, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) return;
        try
        {
            UnscienceState.WindowPlace = (ImGui.GetWindowPos() - ImGui.GetMainViewport().WorkPos, ImGui.GetWindowSize());
            ConsoleStyle.PushWidgetStyle();
            try { Body(); }
            finally
            {
                ConsoleStyle.EndBody();
                ConsoleStyle.PopWidgetStyle();
            }
            Footer();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
    }

    /// <summary>The rail draws a rule on its right edge, which moves as a search shortens the list: this window draws its
    /// own, so the rail's is made too short to see (0 would mean "as high as the rail").</summary>
    private const float NoDivider = 0.01f;

    private void Body()
    {
        var layout = ConsoleStyle.CurrentLayout;
        float pad = ConsoleStyle.ContentPaddingPx;
        var origin = layout.BodyPos + new float2(pad);
        var size = layout.BodySize - new float2(pad * 2f);
        RefreshList();

        // The rail: search, the features (scrolling), and the Toolbox's own page under them.
        float rail = ConsoleWidgets.NavRailWidth(_railLabels) + ImGui.GetStyle().ScrollbarSize;
        float search = ConsoleStyle.FrameHeightPx, item = ConsoleWidgets.NavRailItemHeight(), own = ConsoleWidgets.ButtonHeight;
        ConsoleStyle.BeginBody("unscience-search", origin, new float2(rail, search), ImGuiWindowFlags.NoScrollbar);
        ConsoleUi.TextField("unscience-search", _search, hint: "Search...", width: rail - pad);
        ConsoleStyle.EndBody();

        float listTop = search + pad, listHeight = size.Y - listTop - own - pad;
        ConsoleStyle.BeginBody("unscience-rail", origin + new float2(0f, listTop), new float2(rail, listHeight));
        int active = _listed.FindIndex(s => s.Name == _selected);
        if (_scrollRail && active >= 0)
        {
            ImGui.SetScrollY(active * item - (listHeight - item) * 0.5f);
            _scrollRail = false;
        }
        TraceRail("feature", _labels.Length, item);
        if (_labels.Length == 0) ConsoleUi.Hint("No matches");
        else if (ConsoleWidgets.NavRail("unscience-features", _labels, ref active, _marks, NoDivider, out _)) _selected = _listed[active].Name;
        ImGui.Dummy(new float2(0f, _labels.Length * item));
        ConsoleStyle.EndBody();

        ConsoleStyle.BeginBody("unscience-own", origin + new float2(0f, size.Y - own), new float2(rail, own), ImGuiWindowFlags.NoScrollbar);
        if (ConsoleUi.Button("TOOLBOX OPTIONS", rail - pad, id: "unscience-options")) _selected = SettingsPage;
        ConsoleStyle.EndBody();

        var draw = ImGui.GetWindowDrawList();
        float edge = origin.X + rail + pad * 0.5f;
        draw.AddLine(new float2(edge, origin.Y), new float2(edge, origin.Y + size.Y), ConsoleStyle.HairlineU32, ConsoleStyle.WindowBorderThicknessPx);

        // The page. One child window per feature, so each keeps its own scroll position.
        float left = rail + pad * 2f;
        var submod = Find(_selected);
        ConsoleStyle.BeginBody("unscience-page-" + _selected, origin + new float2(left, 0f), new float2(size.X - left, size.Y));
        if (submod == null) RenderOwnPage();
        else _rendered(submod, SubmodPage.Draw(submod, UnscienceState.ShowModTooltips));
        ConsoleUi.Gap();
        ConsoleStyle.EndBody();
    }

    private string[] _railLabels = Array.Empty<string>();

    /// <summary>The features the rail lists: shown ones, narrowed by the search (title, topic and description).</summary>
    private void RefreshList()
    {
        if (_railLabels.Length == 0) _railLabels = _submods.Select(s => SubmodPage.TitleOf(s).Title.ToUpperInvariant()).ToArray();
        string search = _search.ToString().Trim();
        string key = search + "\n" + string.Concat(_submods.Select(s => IsListed(s) ? '1' : '0'));
        if (key != _listKey)
        {
            _listKey = key;
            string[] words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _listed.Clear();
            _listed.AddRange(_submods.Where(s => IsListed(s)
                && words.All(w => (s.Name + " " + s.Tooltip).Contains(w, StringComparison.OrdinalIgnoreCase))));
            _labels = _listed.Select(s => SubmodPage.TitleOf(s).Title.ToUpperInvariant()).ToArray();
            _marks = new bool[_labels.Length];
        }
        // A dot beside a feature that threw.
        for (int i = 0; i < _marks.Length; i++) _marks[i] = _errorsOf(_listed[i]) is { UpdateErrors: > 0 } or { RenderErrors: > 0 };
    }

    private ISubmod? Find(string name)
    {
        foreach (var submod in _submods)
            if (submod.Name == name) return submod;
        return null;
    }

    private static void TraceRail(string id, int count, float height)
    {
        if (!ConsoleTrace.Enabled) return;
        var min = ImGui.GetCursorScreenPos();
        for (int i = 0; i < count; i++)
            ConsoleTrace.Record($"rail-{id}-{i}", min + new float2(0f, i * height), min + new float2(ImGui.GetWindowWidth() * 0.8f, (i + 1) * height));
    }

    private void Footer()
    {
        ConsoleStyle.BeginFooter();
        if (_saves.Problem is { } problem) ConsoleStyle.FooterWarning(problem);
        else ConsoleStyle.FooterStatus(_saves.Status, pending: false);
        ConsoleStyle.EndFooter();
    }

    // ------------------------------------------------------------------ the Toolbox's own page

    private void RenderOwnPage()
    {
        ConsoleUi.Section("Scene saves", first: true);
        _saves.RenderDetails();

        ConsoleUi.Section("This window");
        bool descriptions = UnscienceState.ShowModTooltips;
        if (ConsoleUi.CheckboxRow("Feature descriptions", "unscience-descriptions", ref descriptions))
            UnscienceState.ShowModTooltips = descriptions;
        bool autoSave = UnscienceState.AutoSaveEnabled;
        if (ConsoleUi.CheckboxRow("Remember layout", "unscience-autosave", ref autoSave, "Keeps this window's place, the open page and the features shown for the next start."))
            UnscienceState.AutoSaveEnabled = autoSave;
        ImGui.BeginDisabled(!autoSave);
        int interval = UnscienceState.SaveIntervalSeconds;
        if (ConsoleUi.DragIntRow("Save layout every", "unscience-autosave-interval", ref interval, 1, 30, 0.1f, " s"))
            UnscienceState.SaveIntervalSeconds = interval;
        ImGui.EndDisabled();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("SAVE LAYOUT NOW", ConsoleUi.ButtonColumn(2))) _saveNow();

        ConsoleUi.Section("Features in the list");
        ConsoleUi.Hint("A feature left out of the list keeps working.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("SHOW ALL", ConsoleUi.ButtonColumn(2), id: "unscience-show-all")) ShowAll(true);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("HIDE ALL", ConsoleUi.ButtonColumn(1), id: "unscience-hide-all")) ShowAll(false);
        ConsoleUi.Gap();
        foreach (var submod in _submods)
        {
            bool shown = IsListed(submod);
            if (ConsoleUi.CheckboxRow(SubmodPage.TitleOf(submod).Title, "unscience-show-" + submod.Name, ref shown, submod.Tooltip))
                _visibility[submod.Name] = shown;
        }
    }
}
