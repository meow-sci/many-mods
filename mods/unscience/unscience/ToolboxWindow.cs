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
/// The list button in the title strip hides the rail: the window gets narrower by it, the page keeps its width, and a
/// filterable dropdown above the page switches features instead.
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

    private readonly ConsoleFilterCombo _picker = new("unscience-feature", "Find a feature...");
    private readonly List<ISubmod> _choices = new();
    private bool _toggleList;
    private float _railSpan, _width;
    private (float Before, float After)? _lastToggle;
    private bool _measureToggle;

    /// <summary>The name of the open feature, or <see cref="SettingsPage"/>.</summary>
    public string Selected => _selected;
    public IReadOnlyDictionary<string, bool> Visibility => _visibility;
    public bool IsListed(ISubmod submod) => _visibility.GetValueOrDefault(submod.Name, true);
    public bool Touring => _tour >= 0;
    public float Width => _width;
    /// <summary>The window's left edge in the work area from the next frame, for the harness; the shell keeps it on screen.</summary>
    public float? MoveTo { get; set; }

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

    /// <summary>Shows or hides the rail as the title button does, from the next frame.</summary>
    public void ShowList(bool shown) => _toggleList = shown != UnscienceState.ShowFeatureList;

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
        if (MoveTo is { } left && UnscienceState.WindowPlace is { } current)
        {
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + new float2(left, current.Position.Y), ImGuiCond.Always);
            MoveTo = null;
        }
        else if (UnscienceState.WindowPlace is { } place)
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + place.Position, ImGuiCond.FirstUseEver);
        else
            ConsoleUi.PlaceFirstUse(0.03f, 0.08f, float2.Zero);
        var size = UnscienceState.WindowPlace?.Size ?? ConsoleUi.InitialSize(60f, 50f);
        var condition = ImGuiCond.FirstUseEver;
        if (_toggleList && _railSpan > 0f)
        {
            size.X = ToggleList(size.X);
            condition = ImGuiCond.Always;
        }
        if (!ConsoleStyle.BeginWindow(Id, "UNSCIENCE TOOLBOX", Signature(), ref visible, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition)) return;
        try
        {
            UnscienceState.WindowPlace = (ImGui.GetWindowPos() - ImGui.GetMainViewport().WorkPos, ImGui.GetWindowSize());
            _width = ImGui.GetWindowWidth();
            if (_measureToggle && _lastToggle is { } toggle) _lastToggle = (toggle.Before, _width);
            _measureToggle = false;
            if (ListButton()) _toggleList = true;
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

    // ------------------------------------------------------------------ hiding the rail

    /// <summary>Hides or shows the rail and gives the window's new width: as much narrower or wider as the rail is, so the
    /// page keeps its own. Toggling straight back gives the width it had, also where the screen or the smallest page
    /// width cut the change short; a window the player resized in between is taken as it is.</summary>
    private float ToggleList(float width)
    {
        _toggleList = false;
        bool show = UnscienceState.ShowFeatureList = !UnscienceState.ShowFeatureList;
        float target = _lastToggle is { } last && MathF.Abs(last.After - width) < 1.5f ? last.Before
            : show ? width + _railSpan
            : MathF.Max(width - _railSpan, MathF.Min(width, 24f * ImGui.GetFontSize()));
        _lastToggle = (width, target);
        _measureToggle = true;
        if (show) _scrollRail = true;
        else _search.Clear();
        return target;
    }

    /// <summary>The shell draws the signature at the left end of the title strip; blanks before it make room for the list
    /// button, where the shell's own collapse button would be (it has no slot for a mod's button).</summary>
    private static string Signature()
    {
        ConsoleStyle.PushSignatureFont();
        float blank = ImGui.CalcTextSize(" ").X;
        ConsoleStyle.PopFont();
        int blanks = blank > 0f ? (int)MathF.Ceiling((ConsoleStyle.CloseButtonSizePx + ConsoleStyle.TitlebarSignatureGapPx) / blank) : 0;
        if (blanks != _blanks) (_blanks, _signature) = (blanks, new string(' ', blanks) + SubmodWindow.Signature);
        return _signature;
    }

    private static int _blanks;
    private static string _signature = SubmodWindow.Signature;

    /// <summary>The list button, drawn like the shell's close button: a window with its side column filled while the rail
    /// is shown. True when clicked.</summary>
    private static bool ListButton()
    {
        var layout = ConsoleStyle.CurrentLayout;
        float side = ConsoleStyle.CloseButtonSizePx, line = ConsoleStyle.WindowBorderThicknessPx;
        var min = layout.TitlebarPos + new float2(ConsoleStyle.TitlebarHorizontalPaddingPx, (layout.TitlebarSize.Y - side) * 0.5f);
        var max = min + new float2(side);
        ImGui.SetCursorScreenPos(min);
        bool clicked = ImGui.InvisibleButton("##unscience-list", new float2(side));
        bool hovered = ImGui.IsItemHovered(), shown = UnscienceState.ShowFeatureList;
        if (ConsoleTrace.Enabled) ConsoleTrace.Record("unscience-list", min, max);
        ConsoleWidgets.ItemTooltip(shown ? "Hide the feature list" : "Show the feature list");

        var draw = ImGui.GetWindowDrawList();
        uint ink = ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextPrimaryU32 : ConsoleStyle.TextMutedU32);
        draw.AddRect(min, max, ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextMutedU32 : ConsoleStyle.FrameU32),
            ConsoleStyle.FrameRoundingPx, ImDrawFlags.None, line);
        var columnMin = min + new float2(side * 0.22f, side * 0.26f);
        var columnMax = min + new float2(side * 0.42f, side * 0.74f);
        if (shown) draw.AddRectFilled(columnMin, columnMax, ink);
        else draw.AddRect(columnMin, columnMax, ink, 0f, ImDrawFlags.None, line);
        for (int i = 0; i < 3; i++)
        {
            float y = MathF.Round(min.Y + side * (0.3f + 0.2f * i)) + 0.5f;
            draw.AddLine(new float2(min.X + side * 0.55f, y), new float2(min.X + side * 0.8f, y), ink, line);
        }
        return clicked;
    }

    /// <summary>The dropdown above the page while the rail is hidden: the listed features by their whole name (so "LCD"
    /// finds Blinky), then the Toolbox's own page.</summary>
    private void FeaturePicker(float2 pos, float width)
    {
        _choices.Clear();
        int current = -1;
        foreach (var submod in _submods)
        {
            if (!IsListed(submod)) continue;
            if (submod.Name == _selected) current = _choices.Count;
            _choices.Add(submod);
        }
        if (_choiceNames.Length != _choices.Count + 1) _choiceNames = new string[_choices.Count + 1];
        for (int i = 0; i < _choices.Count; i++)
            _choiceNames[i] = _errorsOf(_choices[i]) is { UpdateErrors: > 0 } or { RenderErrors: > 0 } ? _choices[i].Name + " (failed)" : _choices[i].Name;
        _choiceNames[^1] = OwnPageLabel;
        if (_selected == SettingsPage) current = _choices.Count;

        ConsoleStyle.BeginBody("unscience-picker", pos, new float2(width, ConsoleStyle.FrameHeightPx), ImGuiWindowFlags.NoScrollbar);
        if (_picker.Draw(_choiceNames, static name => name, current, out int picked, preview: _selected))
            _selected = picked < _choices.Count ? _choices[picked].Name : SettingsPage;
        ConsoleStyle.EndBody();
    }

    private const string OwnPageLabel = "Toolbox options";
    private string[] _choiceNames = Array.Empty<string>();

    // ------------------------------------------------------------------ the rail and the page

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

        float rail = ConsoleWidgets.NavRailWidth(_railLabels) + ImGui.GetStyle().ScrollbarSize;
        _railSpan = rail + pad * 2f;
        if (UnscienceState.ShowFeatureList)
        {
            Rail(origin, size, rail, pad);
            Page(origin + new float2(_railSpan, 0f), new float2(size.X - _railSpan, size.Y));
            return;
        }
        FeaturePicker(origin, size.X);
        float top = ConsoleStyle.FrameHeightPx + pad * 2f;
        Page(origin + new float2(0f, top), new float2(size.X, size.Y - top));
    }

    /// <summary>The rail: search, the features (scrolling), and the Toolbox's own page under them.</summary>
    private void Rail(float2 origin, float2 size, float rail, float pad)
    {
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
        if (ConsoleUi.Button(OwnPageLabel.ToUpperInvariant(), rail - pad, id: "unscience-options")) _selected = SettingsPage;
        ConsoleStyle.EndBody();

        var draw = ImGui.GetWindowDrawList();
        float edge = origin.X + rail + pad * 0.5f;
        draw.AddLine(new float2(edge, origin.Y), new float2(edge, origin.Y + size.Y), ConsoleStyle.HairlineU32, ConsoleStyle.WindowBorderThicknessPx);
    }

    /// <summary>The open page. One child window per feature, so each keeps its own scroll position.</summary>
    private void Page(float2 pos, float2 size)
    {
        var submod = Find(_selected);
        ConsoleStyle.BeginBody("unscience-page-" + _selected, pos, size);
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
