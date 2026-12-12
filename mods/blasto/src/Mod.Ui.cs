using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace Blasto;

public sealed partial class Mod
{
    private bool _confirmClear;
    // Test-harness requests (blasto.window): open the Diagnostics header and scroll one recorded item into view on
    // the next frame the window draws.
    private bool _openDiagnostics, _fitWindow;

    /// <summary>Fits the window's height to the open tab when it opens and when the tab changes.</summary>
    private readonly ConsoleWindowFit _fit = new();
    private int _fittedTab = -1;
    private string? _scrollTo;

    /// <summary>
    /// Centre of each named control the last time it was drawn, in pixels from the game window's top-left, and
    /// whether it was inside its window's visible area. The test harness reads these (blasto.state) to point and
    /// click without knowing the layout.
    /// </summary>
    internal static Dictionary<string, (float2 Point, bool Visible)> UiPoints { get; } = new();

    /// <summary>The "Place test mark below vehicle" button: queue a diagnostic mark and turn the highlight on.</summary>
    private bool PlaceTestMark()
    {
        if (_simulation is not { } sim || !sim.TryPlaceDebugMark(out _)) return false;
        ApplySettings(_settings with { Enabled = true });
        if (_renderer is { } testRenderer) testRenderer.DiagnosticHighlight = true;
        _message = "Test mark placed, highlight on.";
        return true;
    }

    /// <summary>The confirmed "Clear marks" button: runs at the next simulation apply, after the workers join.</summary>
    private void RequestClearMarks() =>
        _commands.Enqueue(() => { ResetSimulation(); _store.Clear(); _message = "Scene marks cleared."; });

    private const string WindowId = "Blasto.Window";
    private const string Signature = "MSC-BLS";
    private static readonly string[] TabNames = ["EFFECTS", "TUNING", "DIAGNOSTICS"];
    private int _tab;
    private int? _requestedTab; // blasto.window tab

    /// <summary>The tab names blasto.window's tab takes (case-insensitive), in order.</summary>
    internal static IReadOnlyList<string> Tabs => TabNames;

    // Which tab draws each recorded control: blasto.window scrollTo opens that tab first.
    private static readonly Dictionary<string, int> ControlTab = new(StringComparer.Ordinal)
    {
        ["Enable"] = 0, ["Dust"] = 0, ["ClearMarks"] = 0, ["ClearConfirm"] = 0, ["ClearCancel"] = 0,
        ["ResetTuning"] = 1,
        ["Highlight"] = 2, ["PlaceTestMark"] = 2, ["CopyDiagnostics"] = 2,
    };

    /// <summary>
    /// The Blasto window in the game's console style (MSC-BLS): EFFECTS (the two switches, saved sites, clearing the
    /// scene), TUNING (surface, buildup and dust multipliers) and DIAGNOSTICS tabs over a scrolling body, and the last
    /// message in the footer.
    /// </summary>
    private void DrawWindow()
    {
        if (!_windowVisible) _fittedTab = -1; // refit when it opens again
        if (!_windowVisible || _disposed) return;
        try
        {
            if (_openDiagnostics) { _tab = 2; _openDiagnostics = false; }
            if (_requestedTab is { } requested) { _tab = requested; _requestedTab = null; }
            if (_scrollTo != null && ControlTab.TryGetValue(_scrollTo, out int tab)) _tab = tab;
            if (_fittedTab != _tab) { _fit.Request(); _fittedTab = _tab; }
            var (size, condition) = _fit.Next(ConsoleUi.InitialSize(30f, 40f));
            if (_fitWindow)
            {
                // blasto.window fit=true: the whole window inside the game window, whatever its size.
                var viewport = ImGui.GetMainViewport();
                ImGui.SetNextWindowPos(viewport.WorkPos + new float2(20, 20), ImGuiCond.Always);
                size = new float2(ConsoleUi.InitialSize(30f, 40f).X, Math.Max(300, viewport.WorkSize.Y - 40));
                condition = ImGuiCond.Always;
                _fitWindow = false;
            }
            else ConsoleUi.PlaceFirstUse(0.03f, 0.08f, new float2(0f, 0f));
            bool open = _windowVisible;
            if (!ConsoleStyle.BeginWindow(WindowId, "BLASTO", Signature, ref open, size,
                    ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
            {
                if (!open) _windowVisible = false;
                return; // it has already ended the window
            }
            try
            {
                _fit.MeasureWindow();
                ConsoleStyle.BeginBody("blasto-body");
                ConsoleStyle.PushWidgetStyle();
                try
                {
                    var tabsMin = ImGui.GetCursorScreenPos();
                    float each = ConsoleStyle.ContentAvailWidth() / TabNames.Length;
                    int picked = ConsoleWidgets.Segmented("blasto-tabs", TabNames, _tab);
                    if (picked >= 0) _tab = picked;
                    // The DIAGNOSTICS segment stands where the Diagnostics header used to.
                    var origin = ImGui.GetMainViewport().Pos;
                    UiPoints["Diagnostics"] = (tabsMin + new float2(each * 2.5f, ConsoleStyle.FrameHeightPx * 0.5f) - origin, true);
                    ConsoleUi.Gap();
                    ConsoleUi.Gap();
                    switch (_tab)
                    {
                        case 1: DrawTuning(); break;
                        case 2: DrawDiagnostics(); break;
                        default: DrawEffects(); break;
                    }

                    _fit.MeasureBody();
                }
                finally
                {
                    ConsoleStyle.PopWidgetStyle();
                    ConsoleStyle.EndBody();
                }
                ConsoleStyle.BeginFooter();
                if (_tuningError.Length > 0) ConsoleStyle.FooterWarning(_tuningError);
                else ConsoleStyle.FooterStatus(_message, pending: false);
                ConsoleStyle.EndFooter();
            }
            finally
            {
                ConsoleStyle.EndWindow();
            }
            if (!open) _windowVisible = false;
        }
        catch (Exception ex)
        { _windowVisible = false; Log($"Controls closed after UI error: {ex.Message}"); }
    }

    private void DrawEffects()
    {
        ConsoleUi.Section("Effects", first: true);
        bool enabled = _settings.Enabled;
        if (ConsoleUi.CheckboxRow("Landing Effects", "blasto-enabled", ref enabled,
                "Scorch marks from exhaust during launch, landing and hovering."))
            ApplySettings(_settings with { Enabled = enabled });
        RecordControl("Enable");
        bool dust = _settings.DustEnabled;
        if (ConsoleUi.CheckboxRow("Landing Dust", "blasto-dust", ref dust, "Dust kicked up by exhaust near the ground."))
            ApplySettings(_settings with { DustEnabled = dust });
        RecordControl("Dust");
        ConsoleUi.Gap();
        ConsoleUi.Hint("Marks stay on the surface after you leave, and are saved with the game.");

        ConsoleUi.Section("This Scene");
        ConsoleUi.Readout("Saved Sites", $"{_store.Count} / {_store.Capacity}");
        if (_store.CapacityRejected > 0) ConsoleUi.Warning("Site limit reached: new locations are skipped.");
        ConsoleUi.Gap();
        if (!_confirmClear)
        {
            if (ConsoleUi.Button("Clear Marks...", ConsoleUi.FullWidth, id: "blasto-clear")) _confirmClear = true;
            RecordControl("ClearMarks");
        }
        else
        {
            ConsoleUi.Hint("Remove every mark in this scene? Saves on disk change only when you save again.");
            ConsoleUi.Gap();
            float half = ConsoleUi.ButtonColumn(2);
            if (ConsoleUi.Button("Clear Marks", half, ConsoleButton.Danger, "blasto-clear-confirm"))
            {
                RequestClearMarks();
                _confirmClear = false;
            }
            RecordControl("ClearConfirm");
            ConsoleUi.SameLine();
            if (ConsoleUi.Button("Cancel", half, id: "blasto-clear-cancel")) _confirmClear = false;
            RecordControl("ClearCancel");
        }
        ConsoleUi.Gap();
        ConsoleUi.Readout("Version", typeof(Mod).Assembly.GetName().Version?.ToString(3) ?? "unknown");
    }

    private void DrawDiagnostics()
    {
        ConsoleUi.Section("Projection", first: true);
        if (_renderer is { } renderer)
        {
            bool highlight = renderer.DiagnosticHighlight;
            if (ConsoleUi.CheckboxRow("Highlight Marks", "blasto-highlight", ref highlight,
                    "Bright magenta projection that ignores lighting and height tolerance. Not saved."))
                renderer.DiagnosticHighlight = highlight;
            RecordControl("Highlight");
            ConsoleUi.Gap();
            ConsoleUi.Hint(renderer.Status);
            foreach (var view in renderer.Views.Where(view => view.IsMain && view.RenderCalls > 0))
                ConsoleUi.Hint($"Viewing {view.BodyId}: {view.SelectedMarkCount} marks sent to terrain. {view.Status}");
        }

        ConsoleUi.Section("Test Mark");
        if (ConsoleUi.Button("Place Test Mark Below Vehicle", ConsoleUi.FullWidth, id: "blasto-test-mark")) PlaceTestMark();
        RecordControl("PlaceTestMark");
        ConsoleWidgets.ItemTooltip("A strong, saved mark within 350 m of dry terrain, at the current size tuning. Turns the highlight on.");
        if (_simulation is { } placement && placement.DebugPlacementStatus.Length > 0
            && placement.DebugPlacementStatus != placement.Status)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint(placement.DebugPlacementStatus);
        }

        ConsoleUi.Section("Status");
        if (_simulation is { } simulation)
        {
            ConsoleUi.Hint(simulation.Status);
            if (simulation.WarpSkipped > 0)
                ConsoleUi.Hint($"Skipped {simulation.WarpSkipped} long physics steps. Existing marks remain intact.");
            if (simulation.QueueRejected > 0)
                ConsoleUi.Warning($"Exposure budget reached: {simulation.QueueRejected} samples skipped.");
        }
        if (_persistence is { } persistence) ConsoleUi.Hint(persistence.Status);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Copy Diagnostics", ConsoleUi.FullWidth, id: "blasto-copy"))
        {
            string report = GetDiagnostics();
            ImGui.SetClipboardText(report);
            Log(report);
            _message = "Diagnostics copied and logged.";
        }
        RecordControl("CopyDiagnostics");

        ConsoleUi.Section("Report");
        ConsoleUi.Hint(GetDiagnostics());
    }

    /// <summary>Records the last row's or button's control (see <see cref="ConsoleUi.LastControl"/>) under
    /// <paramref name="key"/>, and scrolls it into view when the harness asked for it.</summary>
    private void RecordControl(string key)
    {
        var (min, max) = ConsoleUi.LastControl;
        bool visible = ImGui.IsRectVisible(min, max);
        UiPoints[key] = ((min + max) * .5f - ImGui.GetMainViewport().Pos, visible);
        if (_scrollTo == key)
        {
            ImGui.SetScrollFromPosY((min.Y + max.Y) * .5f - ImGui.GetWindowPos().Y, .5f);
            _scrollTo = null;
        }
    }

    private static bool GuardTextInput(ref bool __result)
    {
        if (!KSA.Program.ConsoleWindow.IsOpen && ImGui.GetIO().WantTextInput)
        { __result = true; return false; }
        return true;
    }
}
