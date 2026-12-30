using System.Text.Json;
using System.Text.Json.Nodes;
using Blasto.Core;
using Blasto.Persistence;
using Blasto.Rendering;
using Blasto.Simulation;
using Brutal.Numerics;
using KSA;

namespace Blasto;

// What the in-game test harness reads and drives (src/Harness/AgentCommands.cs, docs/game-tests.md). Every action
// goes through the method the window's own control calls; nothing here re-implements the mod.
public sealed partial class Mod
{
    private const int MaxAgentMarks = 32;

    private static Mod Running() =>
        _instance is { _initialized: true, _disposed: false } self ? self :
            throw new InvalidOperationException("Blasto is not running: " +
                (_instance?._message ?? "it is not loaded") + " The game log has the [Blasto] lines.");

    internal static string AgentState() =>
        _instance is { } self ? self.BuildAgentState().ToJsonString() :
            new JsonObject { ["running"] = false, ["message"] = "Blasto is not loaded." }.ToJsonString();

    internal static string AgentSettings(string? parameters)
    {
        var self = Running();
        var p = Parameters(parameters, "reset", "enabled", "dustEnabled", "intensity", "sizeMultiplier", "visibility",
            "darkness", "streakStrength", "centerStrength", "edgeSoftness", "erosionThreshold", "dustOpacity", "dustSize",
            "dustSpeed", "highlight", "window");
        // The window's "Reset tuning defaults" keeps both enable switches; the switches and values given follow it.
        var current = Bool(p, "reset") == true ? new BlastSettings(self._settings.Enabled, self._settings.DustEnabled) : self._settings;
        var settings = current with
        {
            Enabled = Bool(p, "enabled") ?? current.Enabled,
            DustEnabled = Bool(p, "dustEnabled") ?? current.DustEnabled,
            Intensity = Number(p, "intensity") ?? current.Intensity,
            SizeMultiplier = Number(p, "sizeMultiplier") ?? current.SizeMultiplier,
            Visibility = Number(p, "visibility") ?? current.Visibility,
            Darkness = Number(p, "darkness") ?? current.Darkness,
            StreakStrength = Number(p, "streakStrength") ?? current.StreakStrength,
            CenterStrength = Number(p, "centerStrength") ?? current.CenterStrength,
            EdgeSoftness = Number(p, "edgeSoftness") ?? current.EdgeSoftness,
            ErosionThreshold = Number(p, "erosionThreshold") ?? current.ErosionThreshold,
            DustOpacity = Number(p, "dustOpacity") ?? current.DustOpacity,
            DustSize = Number(p, "dustSize") ?? current.DustSize,
            DustSpeed = Number(p, "dustSpeed") ?? current.DustSpeed,
        };
        if (!self.TryApplyTuning(settings)) throw new ArgumentException(self._tuningError);
        if (Bool(p, "highlight") is { } highlight && self._renderer is { } renderer) renderer.DiagnosticHighlight = highlight;
        if (Bool(p, "window") is { } window) self._windowVisible = window;
        return self.BuildAgentState().ToJsonString();
    }

    internal static string AgentTestMark(string? parameters)
    {
        var self = Running();
        var p = Parameters(parameters, "highlight");
        bool queued = self.PlaceTestMark();
        // The button always turns the highlight on; a test that wants the plain mark at once can say so.
        if (queued && Bool(p, "highlight") == false && self._renderer is { } renderer) renderer.DiagnosticHighlight = false;
        return new JsonObject
        {
            ["queued"] = queued,
            ["status"] = self._simulation?.DebugPlacementStatus,
            ["note"] = "The mark is placed at the next simulation apply; read blasto.state after a short wait.",
        }.ToJsonString();
    }

    internal static string AgentInspect(string? parameters)
    {
        var p = Parameters(parameters, "height", "behind", "along", "side", "fov");
        var vehicle = KSA.Program.ControlledVehicle;
        if (vehicle?.Parent is not Celestial body) throw new InvalidOperationException("No controlled vehicle on a body.");
        var mark = Running()._store.Snapshot().LastOrDefault(m => m.BodyId == body.Id)
            ?? throw new InvalidOperationException("No marks on this body.");

        double Read(string key, double fallback, double min = -500, double max = 500)
        {
            double value = Number(p, key) ?? fallback;
            return double.IsFinite(value) && value >= min && value <= max ? value
                : throw new ArgumentOutOfRangeException(key);
        }

        var aim = mark.CenterCcf + mark.TangentU * Read("along", 0) + mark.TangentV * Read("side", 0);
        var rotation = body.GetCcf2Cce();
        var forward = SurfaceProbe.ToNative(mark.TangentU).Transform(rotation);
        var up = SurfaceProbe.ToNative(Double3.Cross(mark.TangentU, mark.TangentV)).Transform(rotation);
        var offset = up * Read("height", 5, .25, BlastVisualMath.ViewRangeMeters) - forward * Read("behind", 3);
        float fov = (float)Read("fov", 45, 2, 80);
        var viewport = KSA.Program.MainViewport;
        viewport.SetCameraMode(CameraMode.Free);
        var camera = viewport.BaseCamera;
        camera.PositionCce = SurfaceProbe.ToNative(aim).Transform(rotation) - vehicle.GetPositionCce() + offset;
        camera.LocalRotation = Camera.LookAtRotation(-offset, forward);
        viewport.FlyController.CacheOffset();
        camera.SetFieldOfView(fov);
        return new JsonObject { ["id"] = mark.Id.ToString(), ["profile"] = mark.Profile.ToString() }.ToJsonString();
    }

    internal static string AgentClear()
    {
        var self = Running();
        self.RequestClearMarks();
        return new JsonObject
        {
            ["queued"] = true,
            ["note"] = "Cleared at the next simulation apply; read blasto.state after a short wait.",
        }.ToJsonString();
    }

    internal static string AgentRebuild()
    {
        var self = Running();
        long builds = self._renderer?.BuildAttempts ?? 0;
        // The flag a graphics-settings change sets: the next frame runs Program.RebuildRenderer, which calls
        // PlanetRenderer.RebuildFrameResources and so BuildRenderPipeline (Blasto's postfix builds again).
        KSA.Program.ScheduleRendererRebuild();
        return new JsonObject
        {
            ["scheduled"] = true,
            ["buildsBefore"] = builds,
            ["expectBuildsAtLeast"] = builds + 1,
        }.ToJsonString();
    }

    internal static string AgentWindow(string? parameters)
    {
        var self = Running();
        var p = Parameters(parameters, "visible", "diagnostics", "scrollTo", "fit", "tab");
        if (Bool(p, "visible") is { } visible) self._windowVisible = visible;
        if (Bool(p, "diagnostics") == true) self._openDiagnostics = true;
        if (Bool(p, "fit") == true) self._fitWindow = true;
        if (p.TryGetPropertyValue("tab", out var tab) && tab is not null)
        {
            string name = tab.GetValue<string>();
            int index = Tabs.ToList().FindIndex(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0) throw new ArgumentException($"tab must be one of {string.Join(", ", Tabs)}");
            self._requestedTab = index;
        }
        if (p.TryGetPropertyValue("scrollTo", out var scroll) && scroll is not null)
            self._scrollTo = scroll.GetValue<string>();
        return new JsonObject
        {
            ["windowVisible"] = self._windowVisible,
            ["tab"] = Tabs[self._requestedTab ?? self._tab],
            ["note"] = "Takes effect the next time the window draws; blasto.state's ui then has the controls' points.",
        }.ToJsonString();
    }

    internal static string AgentDiagnostics(string? parameters)
    {
        var self = Running();
        var p = Parameters(parameters, "log");
        string report = self.GetDiagnostics();
        // "Copy diagnostics" also writes the report to the game log; the clipboard is left alone here.
        if (Bool(p, "log") == true) Log(report);
        return new JsonObject { ["text"] = report }.ToJsonString();
    }

    private JsonObject BuildAgentState()
    {
        var core = typeof(MeowSci.SurfaceMarks.ContactPolicy).Assembly;
        var marks = _store.Snapshot();
        var vehicle = KSA.Program.ControlledVehicle;
        Celestial? vehicleBody = vehicle?.Parent as Celestial;
        Double3? vehicleCcf = null;
        try
        {
            if (vehicle is not null && vehicleBody is not null)
                vehicleCcf = SurfaceProbe.FromNative(vehicle.GetPositionCce().Transform(vehicleBody.GetCce2Ccf()));
        }
        catch (Exception) { vehicleCcf = null; }

        var program = KSA.Program.Instance;
        return new JsonObject
        {
            ["running"] = _initialized && !_disposed,
            ["core"] = core.Location,
            ["privateCore"] = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(core)
                == System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(typeof(Mod).Assembly),
            ["initialized"] = _initialized,
            ["disposed"] = _disposed,
            ["message"] = _message,
            ["tuningError"] = _tuningError,
            ["version"] = typeof(Mod).Assembly.GetName().Version?.ToString(3),
            ["gameVersion"] = typeof(KSA.Program).Assembly.GetName().Version?.ToString(),
            ["windowVisible"] = _windowVisible,
            // StarMap's Mods menu entry (Mods > Blasto); clicks counts the times it toggled the window.
            ["menu"] = new JsonObject { ["registered"] = _menuItem is not null, ["label"] = MenuLabel, ["clicks"] = _menuClicks },
            ["settings"] = SettingsJson(_settings),
            ["store"] = new JsonObject
            {
                ["count"] = _store.Count,
                ["capacity"] = _store.Capacity,
                ["capacityRejected"] = _store.CapacityRejected,
                ["version"] = _store.Version,
            },
            ["marksByBody"] = new JsonObject(marks.GroupBy(m => m.BodyId).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count()))),
            ["marks"] = new JsonArray(marks.Take(MaxAgentMarks)
                .Select(m => (JsonNode)MarkJson(m, vehicleBody?.Id, vehicleCcf)).ToArray()),
            ["marksTruncated"] = marks.Length > MaxAgentMarks,
            ["vehicle"] = vehicle is null ? null : new JsonObject { ["id"] = vehicle.Id, ["body"] = vehicleBody?.Id },
            ["renderer"] = RendererJson(),
            ["simulation"] = SimulationJson(),
            ["persistence"] = new JsonObject { ["status"] = _persistence?.Status },
            ["game"] = new JsonObject
            {
                ["reflectionProbesActive"] = program?.IsVesselReflectionProbeActive,
                ["terrainTessellation"] = GameSettings.Current.Graphics.TerrainTessellation,
                ["particles"] = GameSettings.Current.Graphics.Particles,
                ["wireframe"] = program is null ? null : KSA.Program.GetPlanetRenderer()?.Wireframe,
            },
            ["ui"] = new JsonObject(UiPoints.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv =>
                KeyValuePair.Create(kv.Key, (JsonNode?)new JsonObject
                {
                    ["x"] = Math.Round(kv.Value.Point.X),
                    ["y"] = Math.Round(kv.Value.Point.Y),
                    ["visible"] = kv.Value.Visible,
                }))),
        };
    }

    private static JsonObject SettingsJson(BlastSettings s) => new()
    {
        ["enabled"] = s.Enabled,
        ["dustEnabled"] = s.DustEnabled,
        ["intensity"] = s.Intensity,
        ["sizeMultiplier"] = s.SizeMultiplier,
        ["visibility"] = s.Visibility,
        ["darkness"] = s.Darkness,
        ["streakStrength"] = s.StreakStrength,
        ["centerStrength"] = s.CenterStrength,
        ["edgeSoftness"] = s.EdgeSoftness,
        ["erosionThreshold"] = s.ErosionThreshold,
        ["dustOpacity"] = s.DustOpacity,
        ["dustSize"] = s.DustSize,
        ["dustSpeed"] = s.DustSpeed,
    };

    private static JsonObject MarkJson(BlastMark m, string? vehicleBody, Double3? vehicleCcf) => new()
    {
        ["id"] = m.Id.ToString(),
        ["bodyId"] = m.BodyId,
        ["profile"] = m.Profile.ToString(),
        ["radius"] = Math.Round(m.Radius, 3),
        ["exposure"] = Math.Round(m.Exposure, 4),
        ["seed"] = m.Seed,
        ["strength"] = Math.Round(m.Strength, 4),
        ["centerCcf"] = new JsonArray(Math.Round(m.CenterCcf.X, 3), Math.Round(m.CenterCcf.Y, 3), Math.Round(m.CenterCcf.Z, 3)),
        ["createdSeconds"] = Math.Round(m.CreatedSeconds, 3),
        ["updatedSeconds"] = Math.Round(m.UpdatedSeconds, 3),
        ["distanceToVehicle"] = vehicleCcf is { } v && vehicleBody == m.BodyId ? Math.Round((m.CenterCcf - v).Length, 2) : null,
    };

    private JsonObject? RendererJson()
    {
        if (_renderer is not { } r) return null;
        var views = r.Views.Where(view => view.RenderCalls > 0).ToArray();
        var main = views.FirstOrDefault(view => view.IsMain);
        var probes = views.Where(view => view.ViewportType == "ReflectionProbe").ToArray();
        return new JsonObject
        {
            ["status"] = r.Status,
            ["ready"] = r.Status.StartsWith("Terrain material renderer ready", StringComparison.Ordinal),
            ["enabled"] = r.Enabled,
            ["highlight"] = r.DiagnosticHighlight,
            // Terrain shaders another mod had replaced; Blasto's marks are added to that mod's version.
            ["shadersFromOtherMods"] = new JsonArray(r.ShadersFromOtherMods.Select(id => (JsonNode)id).ToArray()),
            ["pipelines"] = r.ActivePipelineCount,
            ["builds"] = r.BuildAttempts,
            ["failures"] = r.BuildFailures,
            ["renderCalls"] = r.RenderCalls,
            ["privateBinds"] = r.DescriptorBinds,
            ["swappedRenders"] = r.SwappedRenders,
            // Renders that ran with Blasto's pipelines but never reached the patched bind (the transpiled
            // BindDescriptorSets): zero while the Render seam holds. Renders Blasto leaves stock (effects off, no
            // nearby body) are not swapped, so they do not count here.
            ["unboundSwaps"] = r.SwappedRenders - r.DescriptorBinds,
            ["gpuLimits"] = r.GpuCapabilitiesSummary,
            ["viewSlots"] = r.Views.Count,
            ["mainView"] = main is null ? null : ViewJson(main),
            ["probeViews"] = probes.Length,
            ["probeViewsWithMarks"] = probes.Count(view => view.Status == "Private terrain bound with marks"),
            ["views"] = new JsonArray(views.Select(view => (JsonNode)ViewJson(view)).ToArray()),
        };
    }

    private static JsonObject ViewJson(TerrainViewDiagnostics view) => new()
    {
        ["slot"] = view.Slot,
        ["type"] = view.ViewportType,
        ["main"] = view.IsMain,
        ["body"] = view.BodyId,
        ["status"] = view.Status,
        ["boundWithMarks"] = view.Status == "Private terrain bound with marks",
        ["selected"] = view.SelectedMarkCount,
        ["onBody"] = view.BodyMarkCount,
        ["tooWeak"] = view.WeakMarkCount,
        ["tooFar"] = view.OutOfRangeMarkCount,
        ["overBudget"] = view.BudgetExcludedMarkCount,
        ["nearestMeters"] = double.IsFinite(view.NearestMarkDistanceMeters) ? Math.Round(view.NearestMarkDistanceMeters, 2) : null,
        ["strongest"] = Math.Round(view.StrongestMarkStrength, 4),
        ["largestRadiusMeters"] = Math.Round(view.LargestSelectedRadiusMeters, 3),
        ["renders"] = view.RenderCalls,
        ["binds"] = view.DescriptorBinds,
    };

    private JsonObject? SimulationJson()
    {
        if (_simulation is not { } s) return null;
        return new JsonObject
        {
            ["status"] = s.Status,
            ["enabled"] = s.Enabled,
            ["testPlacement"] = s.DebugPlacementStatus,
            ["solverApplies"] = s.SolverApplyCalls,
            ["captureCalls"] = s.CaptureCalls,
            ["nozzlesExamined"] = s.NozzlesExamined,
            ["queued"] = s.PendingSamples,
            ["capturedSamples"] = s.CapturedSamples,
            ["appliedSamples"] = s.AppliedSamples,
            ["surfaceHits"] = s.SurfaceHits,
            ["surfaceMisses"] = s.SurfaceRejected,
            ["rejectedDeposits"] = s.DepositRejected,
            ["lastSurface"] = s.LastSurfaceResult,
            ["captureErrors"] = s.CaptureErrors,
            ["surfaceErrors"] = s.SurfaceErrors,
            ["tickErrors"] = s.TickErrors,
            ["warpSkipped"] = s.WarpSkipped,
            ["queueRejected"] = s.QueueRejected,
            ["dust"] = new JsonObject
            {
                ["enabled"] = s.DustEnabled,
                ["active"] = s.DustActiveEmitters,
                ["emitted"] = s.DustEmitted,
                ["failed"] = s.DustFailed,
            },
        };
    }

    private static JsonObject Parameters(string? json, params string[] known)
    {
        JsonObject p;
        try { p = string.IsNullOrWhiteSpace(json) ? new JsonObject() : JsonNode.Parse(json) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"Parameters are not a JSON object: {ex.Message}"); }
        foreach (var key in p.Select(kv => kv.Key))
            if (!known.Contains(key, StringComparer.Ordinal))
                throw new ArgumentException($"Unknown parameter '{key}'. Known: {string.Join(", ", known)}.");
        return p;
    }

    private static bool? Bool(JsonObject p, string key)
    {
        if (!p.TryGetPropertyValue(key, out var node) || node is null) return null;
        try { return node.GetValue<bool>(); }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        { throw new ArgumentException($"'{key}' must be true or false."); }
    }

    private static double? Number(JsonObject p, string key)
    {
        if (!p.TryGetPropertyValue(key, out var node) || node is null) return null;
        try { return node.GetValue<double>(); }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        { throw new ArgumentException($"'{key}' must be a number."); }
    }
}
