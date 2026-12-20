using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static class RenderDiagnosticsAgentCommands
{
    [AgentCommand("complex.renderDiagnostics", Summary = "Opens and reads Render Diagnostics and its capture controls.",
        Params = ["open:boolean", "hud:boolean", "capture:boolean", "release:boolean", "hideGlass:boolean",
            "hideShadows:boolean", "hideLights:boolean", "zone:string - empty to show all zones",
            "details:boolean - include per-zone and per-model submission counts"])]
    internal static string Read(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var args = document.RootElement;
        bool? open = Flag("open"), hud = Flag("hud");
        if (open != null || hud != null)
        {
            RenderDiagnosticsWindow.Show(open ?? RenderDiagnosticsWindow.Open, hud ?? RenderDiagnosticsWindow.Hud);
            ConsoleTrace.Enabled = RenderDiagnosticsWindow.Open;
        }
        if (Flag("release") == true) RenderDiagnostics.Release();
        string? problem = Flag("capture") == true ? RenderDiagnostics.Capture() : null;
        RenderDiagnostics.Compare(Flag("hideGlass") ?? RenderDiagnostics.HideGlass,
            Flag("hideShadows") ?? RenderDiagnostics.HideShadows, Flag("hideLights") ?? RenderDiagnostics.HideLights,
            args.TryGetProperty("zone", out var zone) ? zone.GetString() is { Length: > 0 } name ? name : null : RenderDiagnostics.HiddenZone);
        var live = RenderDiagnostics.Live;
        var baseline = RenderDiagnostics.Baseline;
        var scene = live?.Scene;
        return new JsonObject
        {
            ["open"] = RenderDiagnosticsWindow.Open,
            ["hud"] = RenderDiagnosticsWindow.Hud,
            ["held"] = RenderDiagnostics.Held,
            ["cameraHeld"] = SiteCamera.Held,
            ["speed"] = Universe.GetSimulationSpeed(),
            ["problem"] = problem,
            ["baseline"] = baseline != null,
            ["gpuActive"] = Profiler.Gpu.IsActive,
            ["gpuFrames"] = live?.GpuFrames ?? 0,
            ["siteLights"] = live?.SiteLights,
            ["blendedTiming"] = RenderDiagnostics.BlendedTimingInstalled,
            ["hideGlass"] = RenderDiagnostics.HideGlass,
            ["hideShadows"] = RenderDiagnostics.HideShadows,
            ["hideLights"] = RenderDiagnostics.HideLights,
            ["hiddenZone"] = RenderDiagnostics.HiddenZone,
            ["times"] = live == null ? null : JsonSerializer.SerializeToNode(live.Times),
            ["details"] = Flag("details") == true && scene != null
                ? JsonSerializer.SerializeToNode(new { scene.Zones, scene.Models }) : null,
            ["scene"] = scene == null ? null : JsonSerializer.SerializeToNode(new
            {
                scene.Opaque, scene.Blended, scene.Offscreen, scene.Shadows, scene.Batches, scene.ShadowBatches,
                scene.TextureCount, scene.TextureBytes, Zones = scene.Zones.Select(zone => zone.Name).ToArray(), Models = scene.Models.Length,
                ZoneShadowTriangles = scene.Zones.Sum(zone => zone.Shadows.Triangles),
                ModelShadowTriangles = scene.Models.Sum(model => model.Shadows.Triangles),
            }),
            ["captureButton"] = Point("render-diagnostics-capture"),
            ["releaseButton"] = Point("render-diagnostics-release"),
            ["hudButton"] = Point("render-diagnostics-hud"),
        }.ToJsonString();

        bool? Flag(string key) => args.TryGetProperty(key, out var value) ? value.GetBoolean() : null;
    }

    private static JsonArray? Point(string id)
    {
        if (!RenderDiagnosticsWindow.Open || !ConsoleTrace.Controls.TryGetValue(id, out var rect) ||
            !rect.Visible || rect.Frame < ImGui.GetFrameCount() - 2) return null;
        var p = (rect.Min + rect.Max) * 0.5f - ImGui.GetMainViewport().Pos;
        return new JsonArray(p.X, p.Y);
    }
}
