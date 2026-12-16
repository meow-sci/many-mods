using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Trees;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props). A present harness calls these on
// the main thread at the simulation point (no solver running) with JSON text; without one they are never called.

/// <summary>What a test run can ask the rovers system (docs/game-tests.md, "Bridge commands").</summary>
internal static class AgentCommands
{
    private static readonly string[] KindNames = ["sphere", "capsule", "box", "cylinder", "hull", "triangle"];

    [AgentCommand("rover.state",
        Summary = "Rovers: readiness, faults, the physics hook's time (microseconds per call), and per rover its parts, whether near "
            + "ground, microseconds per step for ground and for obstacles, and obstacle counts by shape kind.",
        Params = ["reset:bool - zero the hook's and the rovers' timings first", "parts:bool - list every part as written down for the rig"])]
    internal static string State(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        RoverRegistry? registry = RoverSystem.Registry;
        if (Flag(p, "reset"))
        {
            SimulateHook.Reset();
            if (registry != null)
                foreach (RoverInstance rover in registry.Rovers) ResetTimes(rover);
        }
        var rovers = new JsonArray();
        if (registry != null)
            foreach (RoverInstance rover in registry.Rovers)
                rovers.Add(RoverState(rover, Flag(p, "parts")));
        var faults = new JsonArray();
        foreach (string problem in RoverSystem.PartProblems) faults.Add(problem);
        if (GameAccess.Problem != null) faults.Add(GameAccess.Problem);
        if (RoverPatches.LastRefreshFault != null) faults.Add($"refresh ({RoverPatches.RefreshFaults}x): {RoverPatches.LastRefreshFault}");
        if (SimulateHook.Faults > 0) faults.Add($"physics hook faults: {SimulateHook.Faults}");
        return new JsonObject
        {
            ["ready"] = registry != null && RoverPatches.IsApplied,
            ["faults"] = faults,
            ["partTypes"] = registry?.Parts.Count,
            ["spacing"] = registry?.Spacing,
            ["scans"] = registry?.Scans,
            ["shapesVersion"] = GameAccess.HasShapesVersion,
            ["hook"] = new JsonObject
            {
                ["calls"] = SimulateHook.Calls,
                ["callsWithRovers"] = SimulateHook.CallsWithRovers,
                ["roverSteps"] = SimulateHook.RoverSteps,
                ["nearGroundSteps"] = SimulateHook.NearGroundSteps,
                ["lastMicros"] = Round(SimulateHook.LastMicros, 2),
                ["meanMicros"] = Round(SimulateHook.MeanMicros, 2),
                ["maxMicros"] = Round(SimulateHook.MaxMicros, 2),
            },
            ["rovers"] = rovers,
        }.ToJsonString();
    }

    [AgentCommand("rover.probe",
        Summary = "Runs one rover's ground and obstacle search now and returns the patch heights around the craft, how they compare with "
            + "the terrain function between grid points and with the game's own contact ground, the obstacles with kind, distance, size "
            + "and clutter id, and the game's nearest clutter for comparison. Optionally draws markers at the sampled points.",
        Params = ["id:string - vehicle id (default: the controlled one)", "spacing:number - height grid spacing in metres, for every rover from now on",
            "markers:bool - draw the sampled heights (cyan) and the game's contact ground (red) as small spheres; false clears them",
            "heights:bool - include the whole height grid"])]
    internal static string Probe(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        RoverRegistry registry = RoverSystem.Registry ?? throw new InvalidOperationException("rovers are not running");
        Vehicle vehicle = FindVehicle(p);
        if (p.RootElement.TryGetProperty("spacing", out JsonElement s) && s.ValueKind == JsonValueKind.Number)
        {
            float spacing = s.GetSingle();
            if (!(spacing >= 0.05f && spacing <= 4)) throw new ArgumentException("spacing must be 0.05 to 4 m");
            registry.SetSpacing(spacing);
        }
        RoverInstance rover = registry.Find(vehicle) ?? throw new ArgumentException($"{vehicle.Id} has no rover wheels");
        VehicleUpdateState state = rover.UpdateState ?? throw new InvalidOperationException($"{vehicle.Id} is in no physics bubble yet");
        ConstraintSim sim = state.Bubble?.ConstraintSim ?? throw new InvalidOperationException($"{vehicle.Id}'s bubble has no contact simulation yet");
        if (state.Origin.Parent is not Celestial body) throw new InvalidOperationException($"{vehicle.Id} is not near a body");

        bool near = rover.Sense(sim, state, 1.0 / 60, evenOnRails: true);
        if (rover.LastFault != null && rover.Faults > 0 && rover.Sensed == 0) throw new InvalidOperationException("probe failed: " + rover.LastFault);
        HeightTiles tiles = rover.Tiles;
        GroundPatch patch = rover.Patch;
        BodyReference bodyRef = sim.Simulation.Bodies[state.BepuHandles.Body];
        Vector3 roverPhys = bodyRef.Pose.Position;
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;

        // The patch's grid in map metres, from its origin (in the solver frame, relative to the rover).
        float sp = patch.Spacing;
        Vector3 originRel = patch.Origin;
        var heights = new JsonArray();
        var compare = new Comparison();
        var markers = new List<double3>();
        var colours = new List<float4>();
        bool wantMarkers = Flag(p, "markers"), wantHeights = Flag(p, "heights");
        Span<float> grid = patch.Heights;
        for (int r = 0; r < patch.Rows; r++)
        {
            var row = new JsonArray();
            for (int c = 0; c < patch.Columns; c++)
            {
                Vector3 pointRel = originRel + patch.East * (c * sp) + patch.North * (r * sp) + patch.Up * grid[c + r * patch.Columns];
                Vec3d pointCcf = ToCcf(state, roverPhys + pointRel, fixedFrame, body);
                tiles.ToMap(pointCcf, out double mx, out double my, out double mz);
                double? contact = ContactHeight(sim, state, tiles, mx, my, mz, fixedFrame, body);
                if (contact is { } ch) compare.GridVsContact.Add(mz - ch);
                if (wantHeights) row.Add(Math.Round(mz, 4));
                if (wantMarkers)
                {
                    markers.Add(ToDouble3(pointCcf));
                    colours.Add(new float4(0, 1, 1, 1));
                    if (contact is { } h)
                    {
                        markers.Add(ToDouble3(tiles.Anchor + tiles.East * mx + tiles.North * my + tiles.Up * h));
                        colours.Add(new float4(1, 0, 0, 1));
                    }
                }
                // Cell centres: where bilinear heights stray furthest from the terrain function.
                if (r + 1 < patch.Rows && c + 1 < patch.Columns)
                {
                    float bilinear = 0.25f * (grid[c + r * patch.Columns] + grid[c + 1 + r * patch.Columns] + grid[c + (r + 1) * patch.Columns]
                        + grid[c + 1 + (r + 1) * patch.Columns]);
                    Vector3 centreRel = originRel + patch.East * ((c + 0.5f) * sp) + patch.North * ((r + 0.5f) * sp) + patch.Up * bilinear;
                    tiles.ToMap(ToCcf(state, roverPhys + centreRel, fixedFrame, body), out double cx, out double cy, out double cz);
                    double truth = tiles.SampleAt(cx, cy, new CelestialRadius(body));
                    compare.CentreVsFunction.Add(cz - truth);
                    if (ContactHeight(sim, state, tiles, cx, cy, truth, fixedFrame, body) is { } cc)
                    {
                        compare.CentreVsContact.Add(cz - cc);
                        compare.ContactVsFunction.Add(cc - truth);
                    }
                }
            }
            if (wantHeights) heights.Add(row);
        }
        if (p.RootElement.TryGetProperty("markers", out _))
        {
            if (wantMarkers) ProbeMarkers.Set(body, [.. markers], [.. colours], Math.Clamp(sp * 0.12f, 0.015f, 0.05f));
            else ProbeMarkers.Clear();
        }

        Vec3d roverCcf = ToCcf(state, roverPhys, fixedFrame, body);
        tiles.ToMap(roverCcf, out double rx, out double ry, out double rz);
        var result = new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["body"] = body.Id,
            ["nearGround"] = near,
            ["onRails"] = state.GetReadOnlyProps().Situation.IsOnRails(),
            ["lowestWheelClearance"] = Round(rover.LowestWheelClearance, 3),
            ["groundMicros"] = Round(rover.GroundMicros, 1),
            ["obstacleMicros"] = Round(rover.ObstacleMicros, 1),
            ["map"] = new JsonObject
            {
                ["anchorVersion"] = tiles.AnchorVersion,
                ["roverEast"] = Round(rx, 3), ["roverNorth"] = Round(ry, 3), ["roverUp"] = Round(rz, 3),
                ["mapX"] = Round(tiles.MapX, 3), ["mapY"] = Round(tiles.MapY, 3),
                ["tiles"] = tiles.TileCount, ["sampledNow"] = tiles.SampledNow, ["sampledAhead"] = tiles.SampledAhead,
                ["badSamples"] = tiles.BadSamples, ["clipped"] = tiles.LastPatchClipped,
            },
            ["patch"] = new JsonObject
            {
                ["spacing"] = sp, ["columns"] = patch.Columns, ["rows"] = patch.Rows,
                ["mapOrigin"] = new JsonArray(Round(patch.MapOrigin.X, 3), Round(patch.MapOrigin.Y, 3)),
                ["heights"] = wantHeights ? heights : null,
            },
            ["compare"] = compare.ToJson(),
            ["contactGround"] = state.BepuHandles.Terrain.HasValue,
            ["markers"] = ProbeMarkers.Count,
            ["obstacles"] = Obstacles(rover, tiles, state, fixedFrame, body),
            ["gather"] = GatherCounts(rover.Gather),
            ["clutter"] = NearestClutter(sim, state, roverCcf, rover, tiles, roverPhys, fixedFrame, body),
        };
        return result.ToJsonString();
    }

    private static JsonObject RoverState(RoverInstance rover, bool listParts)
    {
        RoverLayout layout = rover.Layout;
        Vehicle vehicle = rover.Vehicle;
        var kinds = new JsonObject();
        for (int k = 0; k < KindNames.Length; k++) kinds[KindNames[k]] = rover.Gather.KindCounts[k];
        var result = new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["parts"] = layout.Parts.Length,
            ["wheels"] = layout.Wheels.Length,
            ["core"] = layout.Core >= 0 ? layout.Parts[layout.Core].PartId : null,
            ["cores"] = layout.Cores,
            ["batteries"] = layout.Batteries,
            ["motors"] = layout.Motors,
            ["suspensions"] = layout.Suspensions,
            ["controllable"] = vehicle.IsControllable,
            ["situation"] = vehicle.Situation.ToString(),
            ["inBubble"] = rover.UpdateState?.Bubble != null,
            ["nearGround"] = rover.NearGround,
            ["lowestWheelClearance"] = Round(rover.LowestWheelClearance, 3),
            ["steps"] = rover.Steps,
            ["sensed"] = rover.Sensed,
            ["skippedOnRails"] = rover.SkippedOnRails,
            ["skippedFar"] = rover.SkippedFar,
            ["groundMicros"] = Round(rover.GroundMicros, 2),
            ["obstacleMicros"] = Round(rover.ObstacleMicros, 2),
            ["groundMicrosMax"] = Round(rover.GroundMicrosMax, 2),
            ["obstacleMicrosMax"] = Round(rover.ObstacleMicrosMax, 2),
            ["obstacles"] = rover.Obstacles.Count,
            ["kinds"] = kinds,
            ["faults"] = rover.Faults,
            ["lastFault"] = rover.LastFault,
        };
        if (listParts)
        {
            var parts = new JsonArray();
            foreach (PlacedPart part in layout.Parts)
                parts.Add(new JsonObject
                {
                    ["index"] = part.Index, ["parent"] = part.Parent, ["connector"] = part.ParentConnector, ["partId"] = part.PartId,
                    ["position"] = Vec(part.Position, 4), ["orientation"] = new JsonArray(Round(part.Orientation.X, 4), Round(part.Orientation.Y, 4),
                        Round(part.Orientation.Z, 4), Round(part.Orientation.W, 4)),
                });
            result["partList"] = parts;
            var hubs = new JsonArray();
            foreach (RoverWheel wheel in layout.Wheels)
                hubs.Add(new JsonObject { ["part"] = wheel.Part, ["hub"] = Vec(wheel.Hub, 4), ["radius"] = wheel.Radius, ["width"] = wheel.Width });
            result["wheelList"] = hubs;
        }
        return result;
    }

    private static JsonArray Obstacles(RoverInstance rover, HeightTiles tiles, VehicleUpdateState state, bool fixedFrame, Celestial body)
    {
        var list = new JsonArray();
        ObstacleSet set = rover.Obstacles;
        for (int i = 0; i < set.Count; i++)
        {
            ref ConvexShape shape = ref set[i];
            ObstacleInfo info = rover.Gather.Info[i];
            // Where it is East, North and Up of the rover (the solver works relative to the rover's centre of mass).
            Vector3 rel = shape.Position;
            Vec3d d = fixedFrame ? new Vec3d(rel.X, rel.Y, rel.Z) : new Vec3d(rel.X, rel.Y, rel.Z).Rotate(Quaternion.Normalize(body.GetCci2Ccf(state.Origin.Time).ToBepu()));
            list.Add(new JsonObject
            {
                ["kind"] = KindNames[(int)shape.Kind],
                ["source"] = info.Source.ToString(),
                ["clutter"] = info.ClutterId >= 0,
                ["clutterId"] = info.ClutterId >= 0 ? info.ClutterId : null,
                ["handle"] = info.Handle,
                ["child"] = info.Child,
                ["distance"] = Round(info.Distance, 3),
                ["size"] = Vec(info.Extent, 3),
                ["east"] = Round(Vec3d.Dot(d, tiles.East), 3),
                ["north"] = Round(Vec3d.Dot(d, tiles.North), 3),
                ["up"] = Round(Vec3d.Dot(d, tiles.Up), 3),
                ["vertices"] = shape.Kind is ShapeKind.Hull or ShapeKind.Triangle ? shape.VertexCount : null,
                ["inverseMass"] = shape.InverseMass > 0 ? Round(shape.InverseMass, 6) : null,
            });
        }
        return list;
    }

    private static JsonObject GatherCounts(ObstacleGather gather)
    {
        var kinds = new JsonObject();
        for (int k = 0; k < KindNames.Length; k++) kinds[KindNames[k]] = gather.KindCounts[k];
        return new JsonObject
        {
            ["found"] = gather.Found, ["dropped"] = gather.Dropped, ["unsupported"] = gather.Unsupported,
            ["skippedTerrain"] = gather.SkippedTerrain, ["skippedOtherPads"] = gather.SkippedPads, ["hullsTooBig"] = gather.HullsTooBig,
            ["hullCache"] = gather.HullCacheEntries, ["kinds"] = kinds,
        };
    }

    /// <summary>The game's own nearest clutter instances, to check the obstacle list against.</summary>
    private static JsonArray NearestClutter(ConstraintSim sim, VehicleUpdateState state, Vec3d roverCcf, RoverInstance rover, HeightTiles tiles,
        Vector3 roverPhys, bool fixedFrame, Celestial body)
    {
        var list = new JsonArray();
        if (sim.ClutterStatics is not { } clutter || !fixedFrame) return list;
        Span<BubbleClutterStatics.ClutterShapeInstanceCcf> found = stackalloc BubbleClutterStatics.ClutterShapeInstanceCcf[6];
        int count = clutter.GatherNearestInstances(ToDouble3(roverCcf), 15, sim, in state.Origin, found);
        for (int i = 0; i < count; i++)
        {
            var instance = found[i];
            Vec3d rel = new Vec3d(instance.PositionCcf.X, instance.PositionCcf.Y, instance.PositionCcf.Z) - roverCcf;
            ConstraintSim.ReadOnlyShapes[instance.Shape.Type].ComputeBounds(instance.Shape.Index, instance.RotationCcf.ToBepu(), out Vector3 min, out Vector3 max);
            // The obstacle of ours nearest this instance, if any.
            int best = -1;
            float bestGap = float.MaxValue;
            Vector3 relPhys = rel.ToFloat();
            for (int k = 0; k < rover.Obstacles.Count; k++)
            {
                if (rover.Gather.Info[k].ClutterId < 0) continue;
                float gap = Vector3.Distance(rover.Obstacles[k].Position, relPhys);
                if (gap < bestGap)
                {
                    bestGap = gap;
                    best = k;
                }
            }
            list.Add(new JsonObject
            {
                ["east"] = Round(Vec3d.Dot(rel, tiles.East), 3),
                ["north"] = Round(Vec3d.Dot(rel, tiles.North), 3),
                ["up"] = Round(Vec3d.Dot(rel, tiles.Up), 3),
                ["size"] = Vec(max - min, 3),
                ["shapeType"] = instance.Shape.Type,
                ["ours"] = best >= 0 ? best : null,
                ["oursOffset"] = best >= 0 ? Round(bestGap, 4) : null,
                ["oursSize"] = best >= 0 ? Vec(rover.Gather.Info[best].Extent, 3) : null,
            });
        }
        return list;
    }

    /// <summary>Height of the game's contact ground (its terrain collider for this vehicle) at a map point, by a ray down.</summary>
    private static double? ContactHeight(ConstraintSim sim, VehicleUpdateState state, HeightTiles tiles, double x, double y, double near,
        bool fixedFrame, Celestial body)
    {
        if (state.BepuHandles.Terrain is not { } terrain) return null;
        const double above = 5;
        Vec3d startCcf = tiles.Anchor + tiles.East * x + tiles.North * y + tiles.Up * (near + above);
        double3 startBub = ToBub(startCcf, state, fixedFrame, body) - state.Origin.PositionBub;
        Vec3d downCcf = -tiles.Up;
        Vector3 down = fixedFrame ? downCcf.ToFloat() : downCcf.Rotate(Quaternion.Normalize(body.GetCci2Ccf(state.Origin.Time).Inverse().ToBepu())).ToFloat();
        var hit = new TerrainRay { Terrain = terrain, T = float.NaN };
        sim.Simulation.RayCast(new Vector3((float)startBub.X, (float)startBub.Y, (float)startBub.Z), down, 20, sim.BufferPool, ref hit);
        return float.IsNaN(hit.T) ? null : near + above - hit.T;
    }

    private struct TerrainRay : IRayHitHandler
    {
        public StaticHandle Terrain;
        public float T;

        public bool AllowTest(CollidableReference collidable) =>
            collidable.Mobility == CollidableMobility.Static && collidable.StaticHandle.Value == Terrain.Value;

        public bool AllowTest(CollidableReference collidable, int childIndex) => true;

        public void OnRayHit(in RayData ray, ref float maximumT, float t, Vector3 normal, CollidableReference collidable, int childIndex)
        {
            if (float.IsNaN(T) || t < T) T = t;
            maximumT = t;
        }
    }

    /// <summary>Differences in metres, summed for maximum, mean and root mean square.</summary>
    private sealed class Comparison
    {
        public readonly Stat GridVsContact = new(), CentreVsFunction = new(), CentreVsContact = new(), ContactVsFunction = new();

        public JsonObject ToJson() => new()
        {
            ["gridVsContact"] = GridVsContact.ToJson(),
            ["centreVsFunction"] = CentreVsFunction.ToJson(),
            ["centreVsContact"] = CentreVsContact.ToJson(),
            ["contactVsFunction"] = ContactVsFunction.ToJson(),
        };
    }

    private sealed class Stat
    {
        private int _n;
        private double _sum, _squares, _max;

        public void Add(double v)
        {
            if (!double.IsFinite(v)) return;
            _n++;
            _sum += v;
            _squares += v * v;
            _max = Math.Max(_max, Math.Abs(v));
        }

        public JsonObject ToJson() => new()
        {
            ["points"] = _n,
            ["maxAbs"] = _n == 0 ? null : Math.Round(_max, 4),
            ["mean"] = _n == 0 ? null : Math.Round(_sum / _n, 4),
            ["rms"] = _n == 0 ? null : Math.Round(Math.Sqrt(_squares / _n), 4),
        };
    }

    private static Vehicle FindVehicle(JsonDocument p)
    {
        if (p.RootElement.TryGetProperty("id", out JsonElement id) && id.GetString() is { Length: > 0 } name)
        {
            if (Universe.CurrentSystem is { } system)
                foreach (Vehicle v in system.All.OfType<Vehicle>())
                    if (v.Id == name) return v;
            throw new ArgumentException($"no vehicle {name}");
        }
        return Program.ControlledVehicle ?? throw new InvalidOperationException("no vehicle is controlled");
    }

    private static void ResetTimes(RoverInstance rover)
    {
        rover.GroundMicrosMax = rover.ObstacleMicrosMax = 0;
        rover.Steps = rover.Sensed = rover.SkippedFar = rover.SkippedOnRails = 0;
    }

    private static Vec3d ToCcf(VehicleUpdateState state, Vector3 phys, bool fixedFrame, Celestial body)
    {
        double3 bub = state.Origin.PositionBub + new double3(phys.X, phys.Y, phys.Z);
        if (!fixedFrame) bub = bub.Transform(body.GetCci2Ccf(state.Origin.Time));
        return new Vec3d(bub.X, bub.Y, bub.Z);
    }

    private static double3 ToBub(Vec3d ccf, VehicleUpdateState state, bool fixedFrame, Celestial body)
    {
        var v = new double3(ccf.X, ccf.Y, ccf.Z);
        return fixedFrame ? v : v.Transform(body.GetCci2Ccf(state.Origin.Time).Inverse());
    }

    private static double3 ToDouble3(Vec3d v) => new(v.X, v.Y, v.Z);

    private static JsonDocument Parse(string parameters) => JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);

    private static bool Flag(JsonDocument p, string name) =>
        p.RootElement.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static double? Round(double v, int digits) => double.IsFinite(v) ? Math.Round(v, digits) : null;

    private static JsonArray Vec(Vector3 v, int digits) => new(Math.Round(v.X, digits), Math.Round(v.Y, digits), Math.Round(v.Z, digits));
}
