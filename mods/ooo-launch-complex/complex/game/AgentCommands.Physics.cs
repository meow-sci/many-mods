using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;
using Carrier = MeowSci.OutOfOptions.LaunchComplex.Complex.Platform.PlatformCarrier;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness commands for standing on the site and visiting it (docs/game-tests.md, complex-walk, complex-visit).</summary>
internal static class PhysicsAgentCommands
{
    [AgentCommand("complex.visit",
        Summary = "Sends the visiting kitten to a place of scene.json as the window's Visit button does: the controlled or last visiting EVA "
            + "kitten at the site is moved; only when there is none a free kitten of the roster comes out (never a second one, never one "
            + "flying elsewhere). Returns what was done and complex.where for the kitten.",
        Params = ["place:string - a scene place id (vab-floor, vab-gallery, pad, reception, mission-control, science, astronaut-hall, plaza, dish)",
            "at:array - instead of place, [x, y, zFloor] site metres (tests: the start of a walking route)", "yaw:number - with at, degrees from east"])]
    internal static string Visit(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        string result;
        if (p.TryGetProperty("at", out var at))
        {
            // Tests: any floor point, e.g. the start of a walking route.
            var pos = new System.Numerics.Vector3((float)at[0].GetDouble(), (float)at[1].GetDouble(), (float)at[2].GetDouble());
            float yaw = p.TryGetProperty("yaw", out var y) ? (float)(y.GetDouble() * Math.PI / 180) : 0f;
            result = Launch.KittenVisits.Visit(system, "test", new ScenePlace("test", "the test point", pos, yaw));
        }
        else
        {
            string place = p.TryGetProperty("place", out var v) ? v.GetString() ?? "" : throw new ArgumentException("place or at is required");
            result = ComplexWindow.Visit(system, place);
        }
        var roster = new JsonArray();
        foreach (var k in Universe.KittenRoster.Kittens)
            roster.Add(new JsonObject { ["name"] = k.Name, ["assigned"] = k.AssignedVehicleId, ["kia"] = k.Kia, ["retired"] = k.Retired });
        return new JsonObject { ["result"] = result, ["visitor"] = Launch.KittenVisits.Visitor, ["caught"] = Launch.KittenVisits.Caught, ["roster"] = roster }.ToJsonString();
    }

    [AgentCommand("complex.ray",
        Summary = "Casts a ray straight down from a site point through the physics of the site's body and lists every hit: distance, "
            + "whether it is one of our statics, the game's ground, another static or a body (tests only).",
        Params = ["x:number!", "y:number!", "z:number!", "length:number - default 40", "oursOnly:boolean - use the installed site collider origin and report only its statics"])]
    internal static string Ray(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        double x = p.GetProperty("x").GetDouble(), y = p.GetProperty("y").GetDouble(), z = p.GetProperty("z").GetDouble();
        float length = p.TryGetProperty("length", out var l) ? (float)l.GetDouble() : 40f;
        bool oursOnly = p.TryGetProperty("oursOnly", out var only) && only.GetBoolean();
        return SitePhysicsPatches.Ray(site.ToCcf(new double3(x, y, z)), -site.UpCcf, length, oursOnly).ToJsonString();
    }

    [AgentCommand("complex.where",
        Summary = "Where a vehicle (default the controlled one) is on the site: position in site metres (x east, y north, z up; for a kitten "
            + "also feet, z minus the standing height of its centre), speed over the ground, situation, on rails, each body axis dotted "
            + "with up, the craft's spawn bounds bottom above the site origin, the kitten's locomotion mode, and how many vehicles there are.",
        Params = ["vehicle:string - vehicle id"])]
    internal static string Where(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        Vehicle vehicle = p.TryGetProperty("vehicle", out var id)
            ? Universe.CurrentSystem?.All.AsSpan().ToArray().OfType<Vehicle>().FirstOrDefault(x => x.Id == id.GetString())
                ?? throw new ArgumentException($"no vehicle \"{id.GetString()}\"")
            : Program.ControlledVehicle ?? throw new InvalidOperationException("no controlled vehicle");
        var kittens = new JsonArray();
        int vehicles = 0;
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is KittenEva k && !k.IsDisposed) kittens.Add(k.Id);
            if (item is Vehicle { IsDisposed: false }) vehicles++;
        }
        var result = Describe(vehicle, site);
        if (vehicle is not KittenEva && ReferenceEquals(vehicle.Parent, site.Body))
        {
            var body2Ccf = vehicle.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
            double bottom = SiteProbe.Position(vehicle, site).Z + PlatformEdits.BottomFromMass(vehicle, body2Ccf, site.UpCcf);
            if (double.IsFinite(bottom)) result["spawnBottom"] = Math.Round(bottom, 3);
        }
        result["evaKittens"] = kittens;
        result["vehicles"] = vehicles;
        return result.ToJsonString();
    }

    internal static JsonObject Describe(Vehicle vehicle, SiteFrame site)
    {
        var pos = SiteProbe.Position(vehicle, site);
        var vel = SiteProbe.GroundVelocity(vehicle, site);
        var axes = SiteProbe.AxesUp(vehicle, site);
        var o = new JsonObject
        {
            ["id"] = vehicle.Id,
            ["kitten"] = vehicle is KittenEva,
            ["pos"] = new JsonArray(Math.Round(pos.X, 3), Math.Round(pos.Y, 3), Math.Round(pos.Z, 3)),
            ["speed"] = Math.Round(vel.Length(), 3),
            ["situation"] = vehicle.Situation.ToString(),
            ["axesUp"] = new JsonArray(Math.Round(axes.X, 4), Math.Round(axes.Y, 4), Math.Round(axes.Z, 4)),
        };
        if (vehicle is KittenEva kitten)
        {
            o["feet"] = Math.Round(pos.Z - StandingHeight, 3);
            o["mode"] = kitten.LocomotionState.Mode.ToString();
            // A kitten's body -Z is its up: 0 degrees is upright.
            o["tilt"] = Math.Round(Math.Acos(Math.Clamp(-axes.Z, -1, 1)) * 180 / Math.PI, 2);
        }
        return o;
    }

    /// <summary>Height of a standing kitten's centre of mass over the floor (metres), measured on the plaza (complex-visit).</summary>
    internal static double StandingHeight = 0.404;

    [AgentCommand("complex.walk",
        Summary = "Walks the controlled EVA kitten through site waypoints by real input (the TranslateForward key on the kitten, the camera "
            + "held behind it looking at the next waypoint). With route: starts. Without: the walk's state (running, outcome, each "
            + "waypoint reached with feet height and time, the deepest dip under the floor between waypoints, a trace every 0.25 s "
            + "when trace is true). stop true ends it.",
        Params = ["route:array - [[x, y, zFloor], ...] site metres", "onPlatform:boolean - route in the platform's axes (along, left, zFloor), carried with it",
            "sprint:boolean", "stop:boolean", "trace:boolean",
            "standingHeight:number - centre of mass over the floor (default from complex.where)"])]
    internal static string Walk(string parameters)
    {
        var p = Parse(parameters);
        if (p.TryGetProperty("stop", out var s) && s.ValueKind == JsonValueKind.True) KittenWalker.Stop("stopped");
        if (p.TryGetProperty("route", out var route))
        {
            var kitten = Program.ControlledVehicle as KittenEva ?? throw new InvalidOperationException("the controlled vehicle is no EVA kitten");
            var points = route.EnumerateArray().Select(w => (w[0].GetDouble(), w[1].GetDouble(), w[2].GetDouble())).ToArray();
            if (points.Length == 0) throw new ArgumentException("route is empty");
            double standing = p.TryGetProperty("standingHeight", out var h) ? h.GetDouble() : StandingHeight;
            KittenWalker.Start(kitten, points, p.TryGetProperty("sprint", out var sp) && sp.ValueKind == JsonValueKind.True, standing,
                Flag(p, "onPlatform") == true);
        }
        bool trace = p.TryGetProperty("trace", out var t) && t.ValueKind == JsonValueKind.True;
        var arrivals = new JsonArray();
        foreach (var a in KittenWalker.Arrivals) arrivals.Add(new JsonArray(a.Index, a.X, a.Y, a.Z, a.Seconds));
        var o = new JsonObject
        {
            ["running"] = KittenWalker.Running,
            ["outcome"] = KittenWalker.Outcome,
            ["arrivals"] = arrivals,
            ["worstDip"] = Math.Round(KittenWalker.WorstDip, 3),
            ["worstDipAt"] = new JsonArray(Math.Round(KittenWalker.WorstDipAt.X, 2), Math.Round(KittenWalker.WorstDipAt.Y, 2), Math.Round(KittenWalker.WorstDipAt.Z, 2)),
            ["samples"] = KittenWalker.Trace.Count,
        };
        if (trace)
        {
            var samples = new JsonArray();
            foreach (var x in KittenWalker.Trace) samples.Add(new JsonArray(x.Seconds, x.X, x.Y, x.Z, x.Mode));
            o["trace"] = samples;
        }
        return o.ToJsonString();
    }

    [AgentCommand("complex.walk.joints",
        Summary = "The fast walking test: hops [[[x, y, z], ...], ...] (site metres; each hop starts 1 m before a joint and crosses it) "
            + "starts it inside the game: per hop the kitten is put at the first point, waits to stand, walks the rest by real input and "
            + "moves on when it arrives or after 2 s without headway. Without hops: running, done, hops done of all, seconds, worst dip, "
            + "and the failures with positions. stop true ends it.",
        Params = ["hops:array", "sprint:boolean", "stop:boolean"])]
    internal static string WalkJoints(string parameters)
    {
        var p = Parse(parameters);
        if (Flag(p, "stop") == true) JointWalk.Stop();
        if (p.TryGetProperty("hops", out var hops))
            JointWalk.Start(hops.EnumerateArray().Select(h => h.EnumerateArray().Select(w => (w[0].GetDouble(), w[1].GetDouble(), w[2].GetDouble())).ToArray()).ToArray(),
                StandingHeight, Flag(p, "sprint") == true);
        var failures = new JsonArray();
        foreach (var f in JointWalk.Failures)
            failures.Add(new JsonArray(f.Hop, Math.Round(f.X, 2), Math.Round(f.Y, 2), Math.Round(f.Z, 2), f.What));
        return new JsonObject
        {
            ["running"] = JointWalk.Running,
            ["done"] = JointWalk.Done,
            ["hopsDone"] = JointWalk.HopsDone,
            ["hops"] = JointWalk.HopCount,
            ["seconds"] = Math.Round(JointWalk.Seconds, 1),
            ["worstDip"] = Math.Round(JointWalk.WorstDip, 3),
            ["failed"] = JointWalk.Failures.Count,
            ["failures"] = failures,
        }.ToJsonString();
    }

    [AgentCommand("complex.window",
        Summary = "Opens or closes Site Controls, whose Visit list moves a kitten to each place. complex.hud describes the launcher and map.",
        Params = ["open:boolean - default true", "trace:boolean - record real control positions", "scrollTo:string - traced control id to scroll into view"])]
    internal static string Window(string parameters)
    {
        var p = Parse(parameters);
        bool open = !(p.TryGetProperty("open", out var o) && o.ValueKind == JsonValueKind.False);
        ComplexWindow.Show(open);
        if (Flag(p, "trace") is { } trace) ConsoleTrace.Enabled = trace;
        if (p.TryGetProperty("scrollTo", out var scroll)) ConsoleTrace.ScrollTo = scroll.GetString();
        return new JsonObject
        {
            ["open"] = ComplexWindow.Open,
            ["signature"] = ComplexWindow.Signature,
            ["message"] = ComplexPanels.Message,
            ["messageIsError"] = ComplexPanels.MessageIsError,
            ["advancedOpen"] = ComplexWindow.AdvancedOpen,
            ["return"] = SiteControlPoint("carts-return-0"),
            ["advanced"] = SiteControlPoint("fold-complex-advanced"),
            ["site"] = SiteControlPoint("complex-site-on"),
            ["solid"] = SiteControlPoint("complex-collide"),
            ["diagnostics"] = SiteControlPoint("complex-render-diagnostics"),
        }.ToJsonString();
    }

    private static JsonArray? SiteControlPoint(string id)
    {
        if (!ComplexWindow.Open || !ConsoleTrace.Enabled || !ConsoleTrace.Controls.TryGetValue(id, out var rect)
            || !rect.Visible || rect.Frame < ImGui.GetFrameCount() - 2) return null;
        var point = (rect.Min + rect.Max) / 2 - ImGui.GetMainViewport().Pos;
        return new JsonArray(point.X, point.Y);
    }

    [AgentCommand("complex.platform",
        Summary = "The platform: state, rail distance, speed, target, the craft on it and how it stands on the deck against where it stood "
            + "when the roll began (craftOffset: along, across, up metres, tilt degrees from upright, turn degrees against the platform), "
            + "riders carried in the last step, the drawn distance, the colliders' distance, the last message. at \"vab\" or \"pad\" puts it "
            + "there at once, empty (refused while something is on it).",
        Params = ["at:string - vab or pad", "measureRender:boolean - reset the rendered position and heading error measurements"])]
    internal static string Platform(string parameters)
    {
        var p = Parse(parameters);
        if (p.TryGetProperty("measureRender", out var measure) && measure.ValueKind == JsonValueKind.True)
            SiteRenderer.Current?.ResetRenderAlignment();
        var system = System();
        if (system.Run is not { } run || system.Rail is not { } rail || system.Layout is not { } layout)
            throw new InvalidOperationException("no layout");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        if (p.TryGetProperty("at", out var at))
        {
            double target = (at.GetString() ?? "") switch
            {
                "vab" => 0,
                "pad" => rail.Length,
                _ => throw new ArgumentException("at is vab or pad"),
            };
            if (target != run.Distance && OnPlatform(site, rail, run.Distance, layout) is { } who)
                throw new InvalidOperationException($"{who} is on the platform: it stays where it is.");
            Carrier.Place(system, target);
        }
        return PlatformState(system, site).ToJsonString();
    }

    internal static JsonObject PlatformState(LaunchComplexSystem system, SiteFrame site)
    {
        var run = system.Run!;
        var offset = Carrier.CraftOffset(system, site);
        var poseMover = system.Moving!;
        var siteLayout = system.Layout!;
        var deck = poseMover.AtDistance(run.Distance);
        site.ToLatLon(new double3(deck.X, deck.Y, siteLayout.DeckZ), out double latitude, out double longitude, out double height);
        poseMover.FromLocal(run.Distance, 0.35 * siteLayout.Platform.Length, 0.35 * siteLayout.Platform.Width,
            out double deckEdgeX, out double deckEdgeY);
        var standing = Carrier.FindCraft(site, siteLayout, poseMover, run.Distance);
        JsonArray? standingPose = null;
        if (standing != null)
        {
            var p = SiteProbe.Position(standing, site);
            deck.Local(p.X, p.Y, out double along, out double across);
            var body2Ccf = standing.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
            var alongAxis = site.DirectionFromCcf(double3.UnitY.Transform(body2Ccf));
            double heading = Math.IEEERemainder(Math.Atan2(alongAxis.Y, alongAxis.X) - deck.Heading, 2 * Math.PI) * 180 / Math.PI;
            double bottom = p.Z + PlatformEdits.BottomFromMass(standing, body2Ccf, site.UpCcf) - siteLayout.DeckZ;
            standingPose = new JsonArray(Math.Round(along, 4), Math.Round(across, 4), Math.Round(bottom, 4), Math.Round(heading, 4));
        }
        if (SiteRenderer.Current is { } diagnostics) diagnostics.MeasureRenderAlignment = true;
        return new JsonObject
        {
            ["at"] = run.State == RunState.AtPad ? "pad" : run.State == RunState.AtVab ? "vab" : "between",
            ["state"] = run.State.ToString(),
            ["distance"] = Math.Round(run.Distance, 4),
            ["speed"] = Math.Round(run.Speed, 3),
            ["target"] = run.Target,
            ["length"] = Math.Round(run.Length, 3),
            ["craft"] = Carrier.Craft?.Id,
            ["onDeck"] = standing?.Id,
            ["onDeckPose"] = standingPose,
            ["deckPose"] = new JsonArray(Math.Round(deck.X, 4), Math.Round(deck.Y, 4), siteLayout.DeckZ, Math.Round(deck.Heading * 180 / Math.PI, 4)),
            ["deckLocation"] = new JsonArray(latitude, longitude, height),
            ["deckEdge"] = new JsonArray(deckEdgeX, deckEdgeY, siteLayout.DeckZ),
            ["held"] = Carrier.Held,
            ["craftSituation"] = Carrier.Craft?.GetPhysicsStatesMutable().Props.Situation.ToString(),
            ["craftOffset"] = offset is { } o
                ? new JsonArray(Math.Round(o.Along, 4), Math.Round(o.Across, 4), Math.Round(o.Up, 4), Math.Round(o.Tilt, 4), Math.Round(o.Turn, 4))
                : null,
            ["offRails"] = Carrier.OffRails,
            ["riders"] = Carrier.Riders,
            ["drawnDistance"] = Math.Round(Carrier.DrawnDistance(system, site), 4),
            ["renderedDistance"] = SiteRenderer.Current is { } renderer && double.IsFinite(renderer.RenderedPlatformDistance)
                ? Math.Round(renderer.RenderedPlatformDistance, 4) : null,
            ["maximumRenderOffset"] = SiteRenderer.Current?.MaximumRenderOffset,
            ["maximumRenderTurn"] = SiteRenderer.Current?.MaximumRenderTurn,
            ["secondaryRenderSamples"] = SiteRenderer.Current?.SecondaryRenderSamples,
            ["worstRenderDistance"] = SiteRenderer.Current?.WorstRenderDistance,
            ["drawnCraftOffset"] = SiteRenderer.Current?.RenderedCraftOffset is { } rendered
                ? new JsonArray(Math.Round(rendered.Along, 4), Math.Round(rendered.Across, 4), Math.Round(rendered.Up, 4), Math.Round(rendered.Turn, 4))
                : null,
            ["collidersAt"] = SiteColliders.Current?.PlatformDistance,
            ["message"] = Carrier.Message,
            ["failures"] = Carrier.Failures,
            ["problem"] = system.PlatformProblem,
        };
    }

    /// <summary>The first vehicle over the platform's deck (outline plus 1 m, from under the deck to 150 m over it), or null.</summary>
    internal static string? OnPlatform(SiteFrame site, Core.RailPath rail, double distance, Core.SiteLayout layout)
    {
        rail.PlatformPrecise(distance, out double px, out double py, out double heading);
        double halfLength = layout.Platform.Length / 2 + 1, halfWidth = layout.Platform.Width / 2 + 1;
        double c = Math.Cos(heading), s = Math.Sin(heading);
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || !ReferenceEquals(vehicle.Parent, site.Body)) continue;
            var pos = SiteProbe.Position(vehicle, site);
            double dx = pos.X - px, dy = pos.Y - py;
            double along = dx * c + dy * s, across = -dx * s + dy * c;
            if (Math.Abs(along) <= halfLength && Math.Abs(across) <= halfWidth && pos.Z > layout.Platform.UndersideZ - 2 && pos.Z < 160)
                return vehicle.Id;
        }
        return null;
    }

    [AgentCommand("complex.physics",
        Summary = "The site's collision: whether its patches are in, the colliders published (count, missing objects, platform distance), "
            + "simulations holding our statics now and how many, statics added and removed, worker failures, the sync's cost, kitten-on-"
            + "vehicle contacts. measure true starts timing the game's contact passes (ConstraintSim.DetectCollisions and Simulate) and the "
            + "sync from now on; the reply then holds calls, frames and milliseconds per frame. collide and kittensOnVehicles switch those "
            + "features.",
        Params = ["measure:boolean", "collide:boolean", "kittensOnVehicles:boolean", "debug:boolean - each simulation's bodies and our statics"])]
    internal static string PhysicsState(string parameters)
    {
        var p = Parse(parameters);
        if (Flag(p, "collide") is { } collide)
        {
            ComplexOptions.Collide = collide;
            if (!collide) SiteColliders.Withdraw();
        }
        if (Flag(p, "kittensOnVehicles") is { } kov)
        {
            if (kov && !KittensOnVehicles.Installed) throw new InvalidOperationException(System().KittensOnVehiclesProblem ?? "not installed");
            ComplexOptions.KittensOnVehicles = kov;
        }
        if (Flag(p, "measure") == true) Timing.Start();
        var set = SiteColliders.Current;
        var (sims, statics) = SitePhysicsPatches.Present();
        return new JsonObject
        {
            ["installed"] = SitePhysicsPatches.Installed,
            ["collide"] = ComplexOptions.Collide,
            ["kittensOnVehicles"] = ComplexOptions.KittensOnVehicles && KittensOnVehicles.Installed,
            ["colliders"] = set?.Count,
            ["missing"] = SiteColliders.Missing,
            ["firstMissing"] = SiteColliders.FirstMissing,
            ["platformDistance"] = set?.PlatformDistance,
            ["simulations"] = sims,
            ["statics"] = statics,
            ["added"] = SitePhysicsPatches.Added,
            ["removed"] = SitePhysicsPatches.Removed,
            ["failures"] = SitePhysicsPatches.Failures,
            ["kittenVehicleContacts"] = KittensOnVehicles.Contacts,
            ["kittenVehicleFailures"] = KittensOnVehicles.Failures,
            ["timing"] = Timing.Report(),
            ["syncs"] = SitePhysicsPatches.Syncs,
            ["debug"] = Flag(p, "debug") == true ? SitePhysicsPatches.Debug() : null,
        }.ToJsonString();
    }

    /// <summary>Times the game's contact passes and our sync while asked to; installed on first use, never in normal play.</summary>
    private static class Timing
    {
        private static Harmony? _harmony;
        private static long _ticks, _calls, _syncTicks0, _syncs0;
        private static int _frames0;
        private static bool _on;

        public static void Start()
        {
            if (_harmony == null)
            {
                _harmony = new Harmony("MeowSci.OutOfOptions.LaunchComplex.Complex.Timing");
                foreach (var name in new[] { nameof(ConstraintSim.DetectCollisions), nameof(ConstraintSim.Simulate) })
                    _harmony.Patch(AccessTools.Method(typeof(ConstraintSim), name),
                        prefix: new HarmonyMethod(typeof(Timing), nameof(Before)), postfix: new HarmonyMethod(typeof(Timing), nameof(After)));
            }
            Interlocked.Exchange(ref _ticks, 0);
            Interlocked.Exchange(ref _calls, 0);
            _syncTicks0 = SitePhysicsPatches.SyncTicks;
            _syncs0 = SitePhysicsPatches.Syncs;
            _frames0 = Frames;
            _on = true;
        }

        public static int Frames;

        private static void Before(out long __state) => __state = Stopwatch.GetTimestamp();

        private static void After(long __state)
        {
            Interlocked.Add(ref _ticks, Stopwatch.GetTimestamp() - __state);
            Interlocked.Increment(ref _calls);
        }

        public static JsonObject? Report()
        {
            if (!_on) return null;
            int frames = Math.Max(1, Frames - _frames0);
            double ms = 1000.0 / Stopwatch.Frequency;
            long syncTicks = SitePhysicsPatches.SyncTicks - _syncTicks0;
            return new JsonObject
            {
                ["frames"] = frames,
                ["passes"] = Interlocked.Read(ref _calls),
                ["passMsPerFrame"] = Math.Round(Interlocked.Read(ref _ticks) * ms / frames, 4),
                ["syncs"] = SitePhysicsPatches.Syncs - _syncs0,
                ["syncMsPerFrame"] = Math.Round(syncTicks * ms / frames, 4),
            };
        }
    }

    /// <summary>Counts frames for the timing; called once a frame on the main thread.</summary>
    internal static void Frame() => Timing.Frames++;

    private static LaunchComplexSystem System() =>
        LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");

    private static JsonElement Parse(string parameters) =>
        JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters).RootElement.Clone();

    private static bool? Flag(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}
