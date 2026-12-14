using System.Text.Json.Nodes;
using SkyFawkes.Physics;
using SkyFawkes.Rendering;
using SkyFawkes.Settings;
using KSA;
using MeowSci.ModsMenu;

namespace SkyFawkes.Runtime;

/// <summary>The runtime's answers to <see cref="AgentCommands"/>. Main thread, like everything else here.</summary>
internal sealed partial class ReentryRuntime
{
    internal string AgentState()
    {
        var effects = new JsonArray();
        for (int i = 0; i < _effects.Count; i++)
        {
            VehicleEffect effect = _effects[i];
            effects.Add(new JsonObject
            {
                ["vehicle"] = effect.Vehicle.Id,
                ["wallTemperature"] = Number(effect.WallTemperature, 1),
                ["preview"] = effect.WasPreview,
                ["gas"] = GasJson(effect.Gas),
                ["secondsSinceNeeded"] = Number(_realTime - effect.LastSeen, 2),
            });
        }

        ControlledDiagnostics d = _diagnostics;
        JsonObject? controlled = null;
        if (d.Valid)
        {
            controlled = new JsonObject
            {
                ["vehicle"] = Program.ControlledVehicle?.Id,
                ["preview"] = d.Preview,
                ["flight"] = d.Status.ToString(),
                ["airFromPhysics"] = d.FromPhysics,
                ["body"] = d.Body?.Id,
                ["mixture"] = d.MixtureId,
                ["gasBody"] = d.GasBody,
                ["gasSource"] = d.GasSource,
                ["gasFault"] = d.GasFault,
                ["altitude"] = Number(d.Altitude, 1),
                ["speed"] = Number(d.Speed, 2),
                ["mach"] = Number(d.Mach, 3),
                ["density"] = Number(d.Density, 12),
                // False: too slow and too cold for an effect, or no model for this atmosphere; the rest is then zero.
                ["evaluated"] = d.Evaluated,
                ["heatFlux"] = Number(d.HeatFlux, 1),
                ["shockTemperature"] = Number(d.ShockTemperature, 1),
                ["brightness"] = Number(d.Brightness, 6),
                ["wallTemperature"] = Number(d.WallTemperature, 1),
                ["standoff"] = Number(d.Standoff, 4),
                ["noseRadius"] = Number(d.NoseRadius, 4),
                // What the look settings make of this state: the streaming speed that drives every motion (body radii
                // a second, before the game's speed; flow speed), the light's level (light strength; 0 without Cast
                // light), the streak contrast (streakiness), the colours of the shock layer and the wake as drawn,
                // each divided by its largest channel (saturation), and the peak radiance of the trail (trail
                // brightness).
                ["scrollRate"] = Number(d.ScrollRate, 3),
                ["lightIntensity"] = Number(d.LightIntensity, 4),
                // How the lights flicker: the most either way (0 at the onset of the glow, which is steady), and this
                // frame's multipliers on the shock light and the wake light (their mean over time is 1).
                ["lightFlicker"] = Number(d.LightFlickerDepth, 4),
                ["lightFactors"] = new JsonArray(Number(d.LightFactors.X, 4), Number(d.LightFactors.Y, 4)),
                ["streakContrast"] = Number(d.StreakContrast, 4),
                ["shockColor"] = Color(d.ShockColor),
                ["wakeColor"] = Color(d.WakeColor),
                ["trailRadiance"] = Number(d.TrailRadiance, 4),
                // Radius of a disc of the craft's frontal area and the length of the trail, m.
                ["bodyRadius"] = Number(d.BodyRadius, 3),
                ["trailLength"] = Number(d.TrailLength, 2),
                // The most streamers a view draws (those on surfaces the gas does not leave show nothing) and the length
                // of the longest, m.
                ["streamers"] = d.Streamers,
                ["streamerLength"] = Number(d.StreamerLength, 2),
                ["submitted"] = d.Submitted,
                // Share of spark slots alive (0..1), and the most sparks a view draws.
                ["sparkRate"] = Number(d.SparkRate, 4),
                ["sparks"] = d.Sparks,
                ["gas"] = GasJson(d.Gas),
            };
        }

        return new JsonObject
        {
            ["ready"] = _ready,
            ["fault"] = _fault,
            ["lastError"] = RuntimeLog.LastError,
            ["enabled"] = _settings.Enabled,
            // The Mods > Sky Fawkes menu: whether its hook is installed, and in the last frame whether the hook ran
            // (the game drew its menu bar) and whether the submenu was open; then whether the settings window is open.
            ["menu"] = new JsonObject
            {
                ["installed"] = ModsMenu.Installed,
                ["barShown"] = ModsMenu.LastFrameBarShown,
                ["open"] = ModsMenu.LastFrameOpen,
            },
            ["settingsWindow"] = _windowVisible,
            // Whether the window's DIAGNOSTICS tab was the one open when the window was last drawn.
            ["diagnosticsOpen"] = _diagnosticsOpen,
            // The same for its LOOK tab (the advanced look).
            ["advancedLookOpen"] = _advancedLookOpen,
            // The open tab and the centre of each control it drew last frame (ui.pointer coordinates).
            ["settingsUi"] = SettingsUiJson(),
            ["inEditor"] = InEditor,
            // Values of the frame that was last drawn.
            ["drawsSubmitted"] = _submittedThisFrame,
            // The motion's clock (AnimationClock): its speed in the last frame and measured over the last second of
            // real time, in multiples of real time, beside the speed the game is set to and the share of it reached.
            ["animation"] = new JsonObject
            {
                ["speed"] = Number(_clock.Speed, 4),
                ["measuredRate"] = Number(_clock.MeasuredRate, 4),
                ["maxSpeed"] = AnimationClock.MaxSpeed,
                ["simulationSpeed"] = Number(Universe.GetSimulationSpeed(), 4),
                ["achievedFraction"] = Number(Universe.GetAchivedSpeedFraction(), 4),
            },
            // The gas-body diagnostic: the body chosen (null: each vehicle's own), why it gives no gas if it does not,
            // and the bodies of this star system that have an atmosphere.
            ["gas"] = new JsonObject
            {
                ["body"] = _settings.GasBody,
                ["fault"] = _settings.GasBody is not null ? _gasBodyFault : null,
                ["bodies"] = new JsonArray(GasBodies().Select(id => (JsonNode?)JsonValue.Create(id)).ToArray()),
            },
            ["controlled"] = controlled,
            ["effects"] = effects,
            ["renderer"] = new JsonObject
            {
                ["failed"] = _renderer.Failed,
                ["lastError"] = _renderer.LastError,
                // What the last frame recorded: craft solved, solver steps over all craft, boxes made and whether any
                // craft was voxelized; then, over all views, craft marched (and of those the main view's from inside a
                // craft, before the window glass), streamers and sparks.
                ["solved"] = _renderer.Last.Solved,
                ["steps"] = _renderer.Last.Steps,
                ["newBoxes"] = _renderer.Last.NewBoxes,
                ["voxelized"] = _renderer.Last.Voxelized,
                ["marched"] = _renderer.Last.Marched,
                ["beforeGlass"] = _renderer.Last.BeforeGlass,
                ["streamers"] = _renderer.Last.Streamers,
                ["sparks"] = _renderer.Last.Sparks,
                // Craft that have gas, their boxes' GPU memory, and how often a craft was voxelized so far.
                ["craft"] = _renderer.Gases.Count,
                ["megabytes"] = Number(_renderer.Megabytes, 1),
                ["voxelizations"] = _renderer.Voxelizations,
                // From the seat, the lights at the cabin's windows in place of the vehicle's own two, and whether the
                // game's ray tracer took them too (it lights the cabin when its ray tracing is on).
                ["windowLightsLastFrame"] = _renderer.WindowLightsLastFrame,
                ["windowLightsRayTraced"] = _renderer.WindowLightsRayTracedLastFrame,
                // The windows lit last (nearest the camera first): distance from the camera (m), the radius of the
                // disc that lets through as much (m), the normal out of the cabin (ego frame), and the light's level.
                ["windows"] = WindowsShown(),
                ["shaderReloads"] = _renderer.ShaderReloads,
            },
            ["frameHookMilliseconds"] = _settings.DebugTimings
                ? new JsonObject
                {
                    ["last"] = Number(_timings.Last, 4),
                    ["average"] = Number(_timings.Average, 4),
                    ["peakLastSecond"] = Number(_timings.PeakLastSecond, 4),
                }
                : null,
            // The gather, compute and light hooks and every view's draw hook, added up over a frame.
            ["renderHooksMilliseconds"] = _settings.DebugTimings
                ? new JsonObject
                {
                    ["last"] = Number(_hookCosts.Render.Last, 4),
                    ["average"] = Number(_hookCosts.Render.Average, 4),
                    ["peakLastSecond"] = Number(_hookCosts.Render.PeakLastSecond, 4),
                }
                : null,
            // What the hooks allocated on the main thread: nothing in a frame in which no craft gets a box and no
            // pipeline is built.
            ["hooksAllocatedBytes"] = _settings.DebugTimings
                ? new JsonObject
                {
                    ["lastFrame"] = _hookCosts.AllocatedLastFrame,
                    ["total"] = _hookCosts.AllocatedTotal,
                    ["frames"] = _hookCosts.Frames,
                }
                : null,
            ["gameProfiler"] = GameProfilerReport(),
        }.ToJsonString();
    }

    /// <summary>
    /// The mod's rows in the game's profiler (View &gt; Profiler): whether they are registered, whether the main thread
    /// and the GPU are being recorded (while the window is open), and what the profiler holds for each row (ms: the
    /// last complete frame, the average over the frames it keeps, and that average for the whole frame of the source).
    /// </summary>
    private static JsonObject GameProfilerReport()
    {
        CpuProfiler cpu = Profiler.MainThread;
        GpuProfiler gpu = Profiler.Gpu;
        return new JsonObject
        {
            ["registered"] = GameProfiler.Registered,
            ["error"] = GameProfiler.Error,
            ["recordingMainThread"] = cpu.IsActive,
            ["recordingGpu"] = gpu.IsActive && gpu.IsSupported,
            ["frame"] = Row(cpu, GameProfiler.FrameTag),
            ["lights"] = Row(cpu, GameProfiler.LightsTag),
            ["draw"] = Row(cpu, GameProfiler.DrawTag),
            ["gas"] = Row(cpu, GameProfiler.GasTag),
            ["gpuVoxels"] = Row(gpu, GameProfiler.GpuTag(GameProfiler.Gpu.Voxels)),
            ["gpuGas"] = Row(gpu, GameProfiler.GpuTag(GameProfiler.Gpu.Gas)),
            ["gpuGlow"] = Row(gpu, GameProfiler.GpuTag(GameProfiler.Gpu.Glow)),
            ["gpuStreamers"] = Row(gpu, GameProfiler.GpuTag(GameProfiler.Gpu.Streamers)),
        };

        static JsonObject Row(IProfilerSource source, ProfilerTag? tag)
        {
            (double last, double average, double frameAverage, int frames) = GameProfiler.Read(source, tag);
            return new JsonObject
            {
                ["name"] = tag is null ? null : System.Text.Encoding.UTF8.GetString(tag.RawBytes),
                ["last"] = Number(last, 4),
                ["average"] = Number(average, 4),
                ["frameAverage"] = Number(frameAverage, 3),
                ["frames"] = frames,
            };
        }
    }

    /// <summary>A craft's gas, or null when it has none.</summary>
    private static JsonObject? GasJson(CraftGas? gas)
    {
        if (gas is null) return null;
        return new JsonObject
        {
            // Cells across the box (it is twice as long), their size, and what the planner chose that for.
            ["cells"] = gas.Box?.Cells ?? 0,
            ["cellSize"] = Number(gas.Placement.CellSize, 4),
            ["bodyPixels"] = Number(gas.Pixels, 1),
            // Solver steps so far and still to make before the gas counts as settled and is left alone.
            ["steps"] = gas.StepsMade,
            ["stepsLeft"] = Number(gas.Clock.Remaining, 0),
            // How often the gas next to the hull was turned along with it, and the angle between the airflow the gas is
            // solved and drawn for and the craft's own in the same frame, degrees.
            ["turns"] = gas.Turns,
            ["flowLag"] = Number(gas.FlowLag, 3),
            // Times the usual pace its gas is solved at because the craft turns, 1 to 8.
            ["pace"] = Number(gas.Pace, 2),
            ["megabytes"] = Number(gas.Box?.Megabytes ?? 0f, 1),
            // How much of its glow was last drawn from the field at half and at a quarter of its cells across.
            ["halfCopy"] = Number(gas.Copies.X, 2),
            ["quarterCopy"] = Number(gas.Copies.Y, 2),
            // Whether the strands that pass close by the camera were last spread out for it.
            ["closeStrands"] = gas.CloseStrands,
            ["quarterGlow"] = gas.QuarterGlow,
            // Where its first gas came from: "air", "own" (another size of box) or the craft it broke off from.
            ["seededFrom"] = gas.SeededFrom,
            ["voxels"] = gas.Volume is { } v ? new JsonArray(v.Cells.X, v.Cells.Y, v.Cells.Z) : null,
            ["voxelSize"] = Number(gas.Volume?.CellSize ?? 0f, 4),
            ["voxelMeshes"] = gas.Volume?.MeshCount ?? 0,
            ["crew"] = gas.Crew,
        };
    }

    /// <summary>The solver's side of <see cref="AgentCommands.Gas"/>.</summary>
    internal string AgentGas(string? parameters)
    {
        if (!string.IsNullOrWhiteSpace(parameters) && JsonNode.Parse(parameters) is JsonObject given)
        {
            foreach ((string key, JsonNode? value) in given)
            {
                if (value is null) continue;
                switch (key)
                {
                    case "restart": if (value.GetValue<bool>()) _renderer.RestartGas(); break;
                    case "crew": CrewShapes.Enabled = value.GetValue<bool>(); break;
                    case "profile": Profiler.Gpu.IsActive = Profiler.MainThread.IsActive = value.GetValue<bool>(); break;
                    case "count":
                        if (!value.GetValue<bool>()) break;
                        if (Program.ControlledVehicle is not { } vehicle || !_effects.TryGet(vehicle, out VehicleEffect? effect) || effect.Gas is null)
                            throw new InvalidOperationException("The controlled vehicle has no gas to count.");
                        _renderer.Count(effect.Gas);
                        break;
                    default: throw new ArgumentException($"skyfawkes.gas has no parameter '{key}'.");
                }
            }
        }

        var craft = new JsonArray();
        foreach (CraftGas gas in _renderer.Gases)
        {
            JsonObject one = GasJson(gas)!;
            one["vehicle"] = gas.Vehicle.Id;
            craft.Add(one);
        }

        uint[]? counts = _renderer.Counts;
        return new JsonObject
        {
            ["craft"] = craft,
            ["glowing"] = craft.Count(c => (int?)c?["cells"] > 0),
            ["counts"] = counts is null ? null : new JsonObject
            {
                ["solidCells"] = counts[0],
                // Cells the solver had to put back into range: next to none in a healthy flow.
                ["repairedCells"] = counts[1],
                ["maxTemperature"] = Number(counts[2] / 1000.0, 3),
                ["maxDensity"] = Number(counts[3] / 1000.0, 3),
                ["surfacePoints"] = counts[4],
                ["quietCells"] = counts[5],
            },
            ["gameProfiler"] = GameProfilerReport(),
        }.ToJsonString();
    }

    /// <summary>Queues a step of the effect's animation clock; the next frame update applies it, paused or not.</summary>
    internal string AgentAnimate(string? parameters)
    {
        double seconds = 0.0;
        if (!string.IsNullOrWhiteSpace(parameters) && JsonNode.Parse(parameters) is JsonObject given)
        {
            if (given["seconds"] is { } value) seconds = value.GetValue<double>();
            if (given["phase"] is { } phase)
            {
                double at = phase.GetValue<double>();
                if (!double.IsFinite(at) || at < 0.0 || at >= 32768.0) throw new ArgumentException("'phase' must be from 0 to under 32768.");
                _animationPhase = (float)at;
            }
        }

        if (!double.IsFinite(seconds) || seconds < 0.0 || seconds > 60.0)
        {
            throw new ArgumentException("'seconds' must be between 0 and 60.");
        }

        _animationStep += seconds;
        return new JsonObject { ["queuedSeconds"] = _animationStep, ["paused"] = Universe.IsPaused() }.ToJsonString();
    }

    internal string AgentSettings(string? parameters)
    {
        if (!string.IsNullOrWhiteSpace(parameters) && JsonNode.Parse(parameters) is JsonObject changes)
        {
            // Read everything first, so a bad value changes nothing.
            SkyFawkesSettings next = _settings.Clone();
            bool? window = null;
            string? tab = null;
            if (changes["reset"] is { } reset && reset.GetValue<bool>()) next.ResetToDefaults();
            if (changes["resetAdvancedLook"] is { } resetLook && resetLook.GetValue<bool>()) next.ResetAdvancedLook();
            foreach ((string key, JsonNode? value) in changes)
            {
                if (value is null) continue;
                switch (key)
                {
                    case "reset": break;
                    case "window": window = value.GetValue<bool>(); break;
                    case "tab": tab = value.GetValue<string>(); if (Array.FindIndex(TabNames, t => string.Equals(t, tab, StringComparison.OrdinalIgnoreCase)) < 0) throw new ArgumentException($"'tab' must be one of {string.Join(", ", TabNames)}."); break;
                    case "enabled": next.Enabled = value.GetValue<bool>(); break;
                    case "intensity": next.Intensity = value.GetValue<float>(); break;
                    case "trailLength": next.TrailLength = value.GetValue<float>(); break;
                    case "hullGlow": next.HullGlow = value.GetValue<float>(); break;
                    case "debris": next.Debris = value.GetValue<float>(); break;
                    case "saturation": next.Saturation = value.GetValue<float>(); break;
                    case "trailBrightness": next.TrailBrightness = value.GetValue<float>(); break;
                    case "shockBrightness": next.ShockBrightness = value.GetValue<float>(); break;
                    case "streamerLength": next.StreamerLength = value.GetValue<float>(); break;
                    case "streamerBrightness": next.StreamerBrightness = value.GetValue<float>(); break;
                    case "streamerCount": next.StreamerCount = value.GetValue<float>(); break;
                    case "streamerWidth": next.StreamerWidth = value.GetValue<float>(); break;
                    case "streamerTaper": next.StreamerTaper = value.GetValue<float>(); break;
                    case "streamerVariation": next.StreamerVariation = value.GetValue<float>(); break;
                    case "plumeGlow": next.PlumeGlow = value.GetValue<float>(); break;
                    case "detail": next.Detail = value.GetValue<float>(); break;
                    case "solverSpeed": next.SolverSpeed = value.GetValue<float>(); break;
                    case "alwaysSolve": next.AlwaysSolve = value.GetValue<bool>(); break;
                    case "fineGlow": next.FineGlow = value.GetValue<bool>(); break;
                    case "sliceView": next.SliceView = SliceParameter(value); break;
                    case "streakiness": next.Streakiness = value.GetValue<float>(); break;
                    case "flowSpeed": next.FlowSpeed = value.GetValue<float>(); break;
                    case "lightStrength": next.LightStrength = value.GetValue<float>(); break;
                    case "sparkBrightness": next.SparkBrightness = value.GetValue<float>(); break;
                    case "sparkLength": next.SparkLength = value.GetValue<float>(); break;
                    case "sparkSize": next.SparkSize = value.GetValue<float>(); break;
                    case "frontOpacity": next.FrontOpacity = value.GetValue<float>(); break;
                    case "trailOpacity": next.TrailOpacity = value.GetValue<float>(); break;
                    case "farGlow": next.FarGlow = value.GetValue<float>(); break;
                    case "farStart": next.FarStart = value.GetValue<float>(); break;
                    case "resetAdvancedLook": break;
                    case "quality": next.Quality = ParseEnum<PlasmaQuality>(key, value); break;
                    case "castLight": next.CastLight = value.GetValue<bool>(); break;
                    case "debugTimings": next.DebugTimings = value.GetValue<bool>(); break;
                    case "previewEnabled": next.PreviewEnabled = value.GetValue<bool>(); break;
                    case "previewSpeedKms": next.PreviewSpeedKms = value.GetValue<float>(); break;
                    case "previewDensity": next.PreviewDensity = value.GetValue<float>(); break;
                    case "previewFlow": next.PreviewFlow = ParseEnum<PreviewFlow>(key, value); break;
                    case "gasBody": next.GasBody = GasBodyParameter(value); break;
                    default: throw new ArgumentException($"sky-fawkes has no setting '{key}'.");
                }
            }

            if (!next.Enabled) next.PreviewEnabled = false;
            next.Validate();
            if (next.DebugTimings != _settings.DebugTimings)
            {
                // Switching the timings on starts them, and what the hooks allocated, from nothing.
                _timings = default;
                _hookCosts = default;
            }

            _settings.CopyFrom(next);
            if (window is { } visible) _windowVisible = visible;
            if (tab is not null) SelectTab(tab);
        }

        return new JsonObject
        {
            ["enabled"] = _settings.Enabled,
            ["intensity"] = _settings.Intensity,
            ["trailLength"] = _settings.TrailLength,
            ["hullGlow"] = _settings.HullGlow,
            ["debris"] = _settings.Debris,
            ["saturation"] = _settings.Saturation,
            ["trailBrightness"] = _settings.TrailBrightness,
            ["shockBrightness"] = _settings.ShockBrightness,
            ["streamerLength"] = _settings.StreamerLength,
            ["streamerBrightness"] = _settings.StreamerBrightness,
            ["streamerCount"] = _settings.StreamerCount,
            ["streamerWidth"] = _settings.StreamerWidth,
            ["streamerTaper"] = _settings.StreamerTaper,
            ["streamerVariation"] = _settings.StreamerVariation,
            ["plumeGlow"] = _settings.PlumeGlow,
            ["streakiness"] = _settings.Streakiness,
            ["flowSpeed"] = _settings.FlowSpeed,
            ["lightStrength"] = _settings.LightStrength,
            ["sparkBrightness"] = _settings.SparkBrightness,
            ["sparkLength"] = _settings.SparkLength,
            ["sparkSize"] = _settings.SparkSize,
            ["frontOpacity"] = _settings.FrontOpacity,
            ["trailOpacity"] = _settings.TrailOpacity,
            ["farGlow"] = _settings.FarGlow,
            ["farStart"] = _settings.FarStart,
            ["quality"] = _settings.Quality.ToString(),
            ["detail"] = _settings.Detail,
            ["solverSpeed"] = _settings.SolverSpeed,
            ["alwaysSolve"] = _settings.AlwaysSolve,
            ["fineGlow"] = _settings.FineGlow,
            ["sliceView"] = SliceNames[_settings.SliceView],
            ["castLight"] = _settings.CastLight,
            ["debugTimings"] = _settings.DebugTimings,
            ["previewEnabled"] = _settings.PreviewEnabled,
            ["previewSpeedKms"] = _settings.PreviewSpeedKms,
            ["previewDensity"] = _settings.PreviewDensity,
            ["previewFlow"] = _settings.PreviewFlow.ToString(),
            ["gasBody"] = _settings.GasBody,
            ["file"] = _settingsPath,
        }.ToJsonString();
    }

    /// <summary>A body of the current star system that has an atmosphere, or "" for each vehicle's own.</summary>
    private static string? GasBodyParameter(JsonNode value)
    {
        string id = value.GetValueKind() == System.Text.Json.JsonValueKind.String ? value.GetValue<string>().Trim() : throw new ArgumentException("'gasBody' must be a body's id, or \"\" for each vehicle's own.");
        if (id.Length == 0) return null;
        List<string> bodies = GasBodies();
        return bodies.Contains(id) ? id : throw new ArgumentException($"'gasBody' must be one of {string.Join(", ", bodies)}, or \"\".");
    }

    private static int SliceParameter(JsonNode value)
    {
        int index = Array.FindIndex(SliceNames, n => string.Equals(n, value.GetValue<string>(), StringComparison.OrdinalIgnoreCase));
        return index >= 0 ? index : throw new ArgumentException($"'sliceView' must be one of {string.Join(", ", SliceNames)}.");
    }

    private static T ParseEnum<T>(string key, JsonNode value)
        where T : struct, Enum =>
        value.GetValueKind() == System.Text.Json.JsonValueKind.String
        && Enum.TryParse(value.GetValue<string>(), ignoreCase: true, out T parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new ArgumentException($"'{key}' must be one of {string.Join(", ", Enum.GetNames<T>())}.");

    /// <summary>A colour as [r, g, b], rounded.</summary>
    private JsonArray WindowsShown()
    {
        var list = new JsonArray();
        foreach (PlasmaRenderer.WindowSpot w in _renderer.WindowsShown)
        {
            list.Add(new JsonObject
            {
                ["distance"] = Number(w.Distance, 3),
                ["radius"] = Number(Math.Sqrt(w.RadiusSquared), 3),
                ["out"] = new JsonArray(Number(w.Out.X, 3), Number(w.Out.Y, 3), Number(w.Out.Z, 3)),
                ["intensity"] = Number(w.Intensity, 4),
            });
        }

        return list;
    }

    private static JsonArray Color(System.Numerics.Vector3 c) => new(Number(c.X, 4), Number(c.Y, 4), Number(c.Z, 4));

    /// <summary>A rounded number, or null for NaN and infinities, which JSON cannot carry.</summary>
    private static JsonNode? Number(double value, int digits) =>
        double.IsFinite(value) ? JsonValue.Create(Math.Round(value, digits)) : null;
}
