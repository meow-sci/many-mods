using System;
using System.Linq;
using System.Text;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static class RenderDiagnosticsWindow
{
    private const string Window = "ooo-launch-complex-render-diagnostics";
    private static bool _open, _hud, _showModels, _rankShadows;
    private static string? _message;
    private static RenderDiagnostics.SceneSample? _sortedScene;
    private static RenderDiagnostics.Row[] _ranked = [];
    internal static bool Open => _open;
    internal static bool Hud => _hud;

    internal static void Toggle() => Show(!_open, _hud);

    internal static void Show(bool open, bool hud)
    {
        if (!open && _open) RenderDiagnostics.Release();
        (_open, _hud) = (open, hud);
        if (open || hud) RenderDiagnostics.Start();
        else RenderDiagnostics.Stop();
    }

    internal static void Close()
    {
        Show(false, false);
        _ranked = [];
        _sortedScene = null;
        _message = null;
    }

    internal static void Draw()
    {
        if (!_open && !_hud) return;
        RenderDiagnostics.EndFrame();
        RenderDiagnostics.Tick();
        if (_hud) DrawHud();
        if (!_open) return;

        bool open = true;
        if (ConsoleStyle.BeginWindow(Window, "Render Diagnostics", "", ref open, ConsoleUi.InitialSize(40, 43), ImGuiWindowFlags.None))
        {
            try
            {
                ConsoleStyle.BeginBody(Window + "-body");
                ConsoleStyle.PushWidgetStyle();
                try { Body(); }
                finally
                {
                    ConsoleStyle.PopWidgetStyle();
                    ConsoleStyle.EndBody();
                }
            }
            finally { ConsoleStyle.EndWindow(); }
        }
        if (!open) Show(false, _hud);
    }

    private static void Body()
    {
        if (ConsoleUi.Button(_hud ? "Hide live HUD" : "Show live HUD", ConsoleUi.FullWidth, id: "render-diagnostics-hud")) _hud = !_hud;
        if (RenderDiagnostics.Held)
        {
            if (ConsoleUi.Button("Release view", ConsoleUi.FullWidth, id: "render-diagnostics-release")) RenderDiagnostics.Release();
        }
        else if (ConsoleUi.Button("Capture this view", ConsoleUi.FullWidth, ConsoleButton.Primary, "render-diagnostics-capture"))
            _message = RenderDiagnostics.Capture();

        if (_message != null) ConsoleUi.Hint(_message);
        if (RenderDiagnostics.Held) Comparisons();
        if (RenderDiagnostics.Live is not { } live)
        {
            ImGui.Text("Sampling frame times…"u8);
            return;
        }

        Timings(live);
        if (live.Scene is { } scene) SceneRows(scene);
        else ConsoleUi.Hint("Waiting for a launch complex draw sample.");
    }

    private static void Comparisons()
    {
        if (RenderDiagnostics.Position is { } p && RenderDiagnostics.SunHour is { } hour)
            ImGui.Text($"View held at ({p.X:F1}, {p.Y:F1}, {p.Z:F1}) m · solar hour {hour:F2}");
        if (RenderDiagnostics.Baseline is not { Scene: { } scene })
        {
            ImGui.Text("Sampling the captured baseline…"u8);
            return;
        }

        bool glass = RenderDiagnostics.HideGlass, shadows = RenderDiagnostics.HideShadows, lights = RenderDiagnostics.HideLights;
        string? zone = RenderDiagnostics.HiddenZone;
        bool changed = ImGui.Checkbox("Hide glass"u8, ref glass);
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Hide shadows"u8, ref shadows);
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Hide lights"u8, ref lights);
        if (ImGui.BeginCombo("Hidden zone"u8, zone ?? "None"))
        {
            try
            {
                if (ImGui.Selectable("None"u8, zone == null)) { zone = null; changed = true; }
                foreach (var row in scene.Zones)
                    if (ImGui.Selectable(row.Name, row.Name == zone)) { zone = row.Name; changed = true; }
            }
            finally { ImGui.EndCombo(); }
        }
        if (changed) RenderDiagnostics.Compare(glass, shadows, lights, zone);
    }

    private static void Timings(RenderDiagnostics.Snapshot live)
    {
        ImGui.SeparatorText("Frame and pass timing"u8);
        if (live.FrameHistory.Length > 1)
            ImGui.PlotLines("##frame-history"u8, live.FrameHistory, overlayText: "Frame interval · ms"u8, scaleMin: 0,
                graphSize: new float2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight() * 2.5f));
        var baseline = RenderDiagnostics.Baseline;
        if (!ImGui.BeginTable("##render-times"u8, baseline == null ? 3 : 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp)) return;
        try
        {
            ImGui.TableSetupColumn("Stage"u8, ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Median ms"u8);
            ImGui.TableSetupColumn("P95 ms"u8);
            if (baseline != null) ImGui.TableSetupColumn("Δ median"u8);
            ImGui.TableHeadersRow();
            for (int i = 0; i < live.Times.Length; i++)
            {
                var time = live.Times[i];
                bool available = (i < 2 || live.GpuFrames > 0) && (i != 4 || RenderDiagnostics.BlendedTimingInstalled);
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.Text(RenderDiagnostics.TimingNames[i]);
                ImGui.TableNextColumn();
                if (available) ImGui.Text($"{time.Median:F3}"); else ImGui.Text("—"u8);
                ImGui.TableNextColumn();
                if (available) ImGui.Text($"{time.P95:F3}"); else ImGui.Text("—"u8);
                if (baseline == null) continue;
                ImGui.TableNextColumn();
                if (available && (i < 2 || baseline.GpuFrames > 0)) ImGui.Text($"{time.Median - baseline.Times[i].Median:+0.000;-0.000;0.000}");
                else ImGui.Text("—"u8);
            }
        }
        finally { ImGui.EndTable(); }
        ComplexPanels.LiveHint($"Frame interval includes the frame cap. GPU passes include stock KSA rendering. Site CPU {live.SiteCpu:F3} ms · {live.SiteLights} site lights.");
        if (ImGui.SmallButton("Copy report"u8)) CopyReport(live, baseline);
    }

    private static void CopyReport(RenderDiagnostics.Snapshot live, RenderDiagnostics.Snapshot? baseline)
    {
        var text = new StringBuilder("Launch complex render diagnostics\n");
        if (RenderDiagnostics.Position is { } position && RenderDiagnostics.SunHour is { } hour)
            text.AppendLine($"Site ({position.X:F2}, {position.Y:F2}, {position.Z:F2}) m, solar hour {hour:F2}");
        text.AppendLine($"Hidden: glass={RenderDiagnostics.HideGlass}, site shadows={RenderDiagnostics.HideShadows}, " +
            $"site lights={RenderDiagnostics.HideLights}, zone={RenderDiagnostics.HiddenZone ?? "none"}");
        for (int i = 0; i < live.Times.Length; i++)
        {
            if (i >= 2 && (live.GpuFrames == 0 || i == 4 && !RenderDiagnostics.BlendedTimingInstalled)) continue;
            var time = live.Times[i];
            text.Append($"{RenderDiagnostics.TimingNames[i]} {time.Median:F3} ms median, {time.P95:F3} ms p95");
            if (baseline != null) text.Append($", baseline {baseline.Times[i].Median:F3} ms");
            text.AppendLine();
        }
        if (live.Scene is { } scene)
        {
            text.AppendLine($"Triangles submitted: opaque {scene.Opaque.Triangles:N0}, blended {scene.Blended.Triangles:N0}, " +
                $"offscreen {scene.Offscreen.Triangles:N0}, across shadow cascades {scene.Shadows.Triangles:N0}");
            text.AppendLine($"Batches: static {scene.Batches:N0}, across shadow cascades {scene.ShadowBatches:N0}");
            text.AppendLine($"Referenced textures: {scene.TextureCount:N0}, {scene.TextureBytes / 1048576.0:F1} MiB allocated");
            text.AppendLine("Top models by submitted camera and shadow triangles:");
            foreach (var row in scene.Models.OrderByDescending(row => row.Camera.Triangles + row.Shadows.Triangles).Take(10))
                text.AppendLine($"  {row.Name}: {row.Camera.Triangles:N0} camera, {row.Shadows.Triangles:N0} shadow");
        }
        ImGui.SetClipboardText(text.ToString());
    }

    private static void SceneRows(RenderDiagnostics.SceneSample scene)
    {
        ImGui.SeparatorText("Launch complex submissions"u8);
        ImGui.Text($"Opaque {scene.Opaque.Triangles:N0} · blended {scene.Blended.Triangles:N0} triangles");
        ImGui.Text($"Offscreen casters {scene.Offscreen.Triangles:N0} · cascade draws {scene.Shadows.Triangles:N0} triangles");
        ImGui.Text($"{scene.Batches:N0} static batches · {scene.ShadowBatches:N0} shadow batches across cascades");
        ImGui.Text($"{scene.TextureCount:N0} referenced textures · {scene.TextureBytes / 1048576.0:F1} MiB allocated");

        bool reSort = ImGui.Checkbox("By model"u8, ref _showModels);
        ImGui.SameLine();
        reSort |= ImGui.Checkbox("Rank by cascade triangles"u8, ref _rankShadows);
        if (reSort || !ReferenceEquals(scene, _sortedScene))
        {
            _sortedScene = scene;
            _ranked = (_showModels ? scene.Models : scene.Zones)
                .OrderByDescending(row => _rankShadows ? row.Shadows.Triangles : row.Camera.Triangles + row.Offscreen.Triangles)
                .ThenBy(row => row.Name, StringComparer.Ordinal).ToArray();
        }
        if (!ImGui.BeginTable("##render-ranking"u8, 5, ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg,
                new float2(0, ImGui.GetTextLineHeightWithSpacing() * 10))) return;
        try
        {
            ImGui.TableSetupColumn(_showModels ? "Model"u8 : "Zone"u8, ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Instances"u8);
            ImGui.TableSetupColumn("Camera tris"u8);
            ImGui.TableSetupColumn("Offscreen tris"u8);
            ImGui.TableSetupColumn("Shadow tris"u8);
            ImGui.TableHeadersRow();
            ImGuiListClipper clipper = default;
            clipper.Begin(_ranked.Length);
            while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var row = _ranked[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.Text(row.Name);
                if (ImGui.IsItemHovered()) ImGui.SetTooltip($"{row.Name} · {row.Batches:N0} static batches");
                ImGui.TableNextColumn(); ImGui.Text($"{row.Camera.Instances + row.Offscreen.Instances:N0}");
                ImGui.TableNextColumn(); ImGui.Text($"{row.Camera.Triangles:N0}");
                ImGui.TableNextColumn(); ImGui.Text($"{row.Offscreen.Triangles:N0}");
                ImGui.TableNextColumn(); ImGui.Text($"{row.Shadows.Triangles:N0}");
            }
            clipper.End();
        }
        finally { ImGui.EndTable(); }
    }

    private static void DrawHud()
    {
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos + new float2(viewport.WorkSize.X - 18, 40), ImGuiCond.Always, new float2(1, 0));
        ImGui.SetNextWindowBgAlpha(.84f);
        if (ImGui.Begin("Render Diagnostics##live"u8, ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
        {
            if (RenderDiagnostics.Live is { } view)
            {
                ImGui.Text($"Frame {view.Times[0].Median:F2} ms · CPU {view.Times[1].Median:F2} · GPU {view.Times[2].Median:F2}");
                ImGui.Text($"Opaque {view.Times[3].Median:F2} · blended {view.Times[4].Median:F2} · shadows {view.Times[5].Median:F2} ms");
                if (view.Scene is { } scene)
                    ImGui.Text($"Camera {scene.Opaque.Triangles + scene.Blended.Triangles:N0} tris · shadows {scene.Shadows.Triangles:N0} tris");
            }
            else ImGui.Text("Sampling…"u8);
        }
        ImGui.End();
    }
}
