using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Blasto;

public sealed partial class Mod
{
    private bool _confirmClear;
    // Test-harness requests (blasto.window): open the Diagnostics header and scroll one recorded item into view on
    // the next frame the window draws.
    private bool _openDiagnostics, _fitWindow;
    private string? _scrollTo;

    /// <summary>
    /// Centre of each named control the last time it was drawn, in pixels from the game window's top-left, and
    /// whether it was inside its window's visible area. The test harness reads these (blasto.state) to point and
    /// click without knowing the layout.
    /// </summary>
    internal static Dictionary<string, (float2 Point, bool Visible)> UiPoints { get; } = new();

    private void RecordItem(string key)
    {
        UiPoints[key] = ((ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - ImGui.GetMainViewport().Pos, ImGui.IsItemVisible());
        if (_scrollTo == key) { ImGui.SetScrollHereY(.5f); _scrollTo = null; }
    }

    private static void DrawMenu()
    {
        if (_instance is not { _disposed: false } self) return;
        bool open = ImGui.BeginMenu("Blasto");
        self.RecordItem("Menu");
        if (!open) return;
        try
        {
            if (ImGui.MenuItem("Landing effects...")) self._windowVisible = true;
            self.RecordItem("MenuLandingEffects");
        }
        finally { ImGui.EndMenu(); }
    }

    /// <summary>The "Place test mark below vehicle" button: queue a diagnostic mark and turn the highlight on.</summary>
    private bool PlaceTestMark()
    {
        if (_simulation is not { } sim || !sim.TryPlaceDebugMark(out _)) return false;
        ApplySettings(_settings with { Enabled = true });
        if (_renderer is { } testRenderer) testRenderer.DiagnosticHighlight = true;
        _message = "Projection highlight enabled. Turn it off to inspect the normal surface effect.";
        return true;
    }

    /// <summary>The confirmed "Clear marks" button: runs at the next simulation apply, after the workers join.</summary>
    private void RequestClearMarks() =>
        _commands.Enqueue(() => { ResetSimulation(); _store.Clear(); _message = "Scene marks cleared."; });

    private void DrawWindow()
    {
        if (!_windowVisible || _disposed) return;
        try
        {
            if (_fitWindow)
            {
                // blasto.window fit=true: the whole window inside the game window, whatever its size.
                var viewport = ImGui.GetMainViewport();
                ImGui.SetNextWindowPos(viewport.WorkPos + new float2(20, 20), ImGuiCond.Always);
                ImGui.SetNextWindowSize(new float2(600, Math.Max(300, viewport.WorkSize.Y - 40)), ImGuiCond.Always);
                _fitWindow = false;
            }
            else ImGui.SetNextWindowSize(new float2(600, 780), ImGuiCond.FirstUseEver);
            bool contents = ImGui.Begin("Blasto — landing effects", ref _windowVisible);
            try
            {
                if (!contents) return;
                ImGui.Text($"Blasto {typeof(Mod).Assembly.GetName().Version?.ToString(3) ?? "unknown"}");
                bool enabled = _settings.Enabled;
                bool dust = _settings.DustEnabled;
                if (ImGui.Checkbox("Enable landing effects", ref enabled))
                    ApplySettings(_settings with { Enabled = enabled });
                RecordItem("Enable");
                if (ImGui.Checkbox("Landing dust", ref dust))
                    ApplySettings(_settings with { DustEnabled = dust });
                RecordItem("Dust");
                ImGui.TextWrapped("Marks build up with exhaust pressure and time during launch, landing and hovering. They stay with the surface after the vehicle leaves. Effects and settings are stored with KSA saves.");
                DrawTuning();
                ImGui.Separator();
                ImGui.Text($"Saved sites: {_store.Count} / {_store.Capacity}");
                if (_openDiagnostics) { ImGui.SetNextItemOpen(true, ImGuiCond.Always); _openDiagnostics = false; }
                bool diagnosticsOpen = ImGui.CollapsingHeader("Diagnostics"u8);
                RecordItem("Diagnostics");
                if (diagnosticsOpen)
                {
                    if (_renderer is { } renderer)
                    {
                        ImGui.TextWrapped(renderer.Status);
                        foreach (var view in renderer.Views.Where(view => view.IsMain && view.RenderCalls > 0))
                            ImGui.TextWrapped($"Viewing {view.BodyId}: {view.SelectedMarkCount} marks sent to terrain. {view.Status}");
                        bool highlight = renderer.DiagnosticHighlight;
                        if (ImGui.Checkbox("Highlight marks (diagnostic)", ref highlight))
                            renderer.DiagnosticHighlight = highlight;
                        RecordItem("Highlight");
                    }
                    if (_simulation is { } simulation)
                    {
                        ImGui.TextWrapped(simulation.Status);
                        if (simulation.WarpSkipped > 0)
                            ImGui.TextWrapped($"Skipped {simulation.WarpSkipped} long physics steps. Existing marks remain intact.");
                        if (simulation.QueueRejected > 0)
                            ImGui.TextWrapped($"Exposure budget reached: {simulation.QueueRejected} samples skipped.");
                    }
                    if (_store.CapacityRejected > 0)
                        ImGui.TextWrapped("Site limit reached. Existing marks are preserved; new locations are skipped.");
                    if (_persistence is { } persistence) ImGui.TextWrapped(persistence.Status);
                    ImGui.Separator();
                    if (ImGui.Button("Place test mark below vehicle")) PlaceTestMark();
                    RecordItem("PlaceTestMark");
                    if (_simulation is { } placement) ImGui.TextWrapped(placement.DebugPlacementStatus);
                    ImGui.TextWrapped("Creates a strong, persistent test mark within 350 m of dry terrain and enables a bright magenta projection highlight. Appearance uses the current size tuning. Highlight is temporary and ignores lighting and height tolerance.");
                    if (ImGui.Button("Copy diagnostics"))
                    {
                        string report = GetDiagnostics();
                        ImGui.SetClipboardText(report);
                        Log(report);
                        _message = "Diagnostics copied to clipboard and written to the game log.";
                    }
                    RecordItem("CopyDiagnostics");
                    ImGui.TextWrapped(GetDiagnostics());
                }
                if (!_confirmClear)
                {
                    if (ImGui.Button("Clear this scene's marks...")) _confirmClear = true;
                    RecordItem("ClearMarks");
                }
                else
                {
                    ImGui.TextWrapped("Remove all marks in the current scene? Existing disk saves change only when saved again.");
                    if (ImGui.Button("Clear marks"))
                    {
                        RequestClearMarks();
                        _confirmClear = false;
                    }
                    RecordItem("ClearConfirm");
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel")) _confirmClear = false;
                    RecordItem("ClearCancel");
                }
                ImGui.Separator();
                ImGui.TextWrapped(_message);
            }
            finally { ImGui.End(); }
        }
        catch (Exception ex)
        { _windowVisible = false; Log($"Controls closed after UI error: {ex.Message}"); }
    }

    private static bool GuardTextInput(ref bool __result)
    {
        if (!KSA.Program.ConsoleWindow.IsOpen && ImGui.GetIO().WantTextInput)
        { __result = true; return false; }
        return true;
    }
}
