using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Collision debug views for wheel tests (docs/game-tests.md, "rover.debugViews"): the game's physics terrain mesh
/// (<c>Program.ShowPhysicsDebug</c>, <c>Vehicle._showTerrain</c>, <c>BubbleTerrainBlocks.DebugDraw</c>) and boulder collision
/// meshes (<c>ClutterEcotypePhysicalData.DebugDrawColliders</c>), and our own layer over the controlled rover (or the first):
/// the height grid the wheels really use (cyan), each wheel's contact point (red) and its normal (yellow dots). A test aid:
/// it costs frame time, so it stays off for timing scenarios and for shot lists that judge looks. Main thread.
/// </summary>
internal static class DebugViews
{
    public static bool On { get; private set; }
    private static readonly HarmonyLib.AccessTools.FieldRef<bool>? ShowTerrain = Static("_showTerrain");
    private static int _frame;
    private static readonly List<double3> Points = [];
    private static readonly List<float4> Colours = [];

    private static HarmonyLib.AccessTools.FieldRef<bool>? Static(string name)
    {
        try { return HarmonyLib.AccessTools.StaticFieldRefAccess<bool>(HarmonyLib.AccessTools.Field(typeof(Vehicle), name)); }
        catch (Exception) { return null; }
    }

    public static JsonObject Set(bool on)
    {
        On = on;
        Program.ShowPhysicsDebug = on;
        if (ShowTerrain != null) ShowTerrain() = on;
        BubbleTerrainBlocks.DebugDraw = on;
        ClutterEcotypePhysicalData.DebugDrawColliders = on;
        if (!on) ProbeMarkers.Clear();
        return State();
    }

    /// <summary>The rover system stops: the game's debug views go back off if we switched them on (review 6).</summary>
    public static void Stop()
    {
        if (On) Set(false);
    }

    public static JsonObject State() => new()
    {
        ["on"] = On,
        ["showPhysicsDebug"] = Program.ShowPhysicsDebug,
        ["showTerrain"] = ShowTerrain != null ? ShowTerrain() : null,
        ["terrainBlocksDebugDraw"] = BubbleTerrainBlocks.DebugDraw,
        ["clutterColliders"] = ClutterEcotypePhysicalData.DebugDrawColliders,
        ["roverLayerMarkers"] = ProbeMarkers.Count,
    };

    /// <summary>Every few frames while on: our layer from the rover's ground patch and its last step's contacts.</summary>
    public static void Frame(RoverRegistry registry)
    {
        if (!On || ++_frame % 6 != 0) return;
        // The physics window copies _showTerrain into the blocks only while it is drawn: keep it set.
        BubbleTerrainBlocks.DebugDraw = true;
        RoverInstance? rover = null;
        foreach (RoverInstance r in registry.Rovers)
            if (ReferenceEquals(r.Vehicle, Program.ControlledVehicle) || rover == null) rover = r;
        if (rover?.UpdateState is not { } state || state.Bubble?.ConstraintSim is not { } sim || state.Origin.Parent is not Celestial body) return;
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
        Vector3 roverPhys = sim.Simulation.Bodies[state.BepuHandles.Body].Pose.Position;
        // Reused lists; called from the ApplyVehicleSolvers postfix while the workers are idle, so the patch is not being refilled (review 6).
        List<double3> points = Points;
        List<float4> colours = Colours;
        points.Clear();
        colours.Clear();
        GroundPatch patch = rover.Patch;
        Span<float> grid = patch.Heights;
        for (int r = 0; r < patch.Rows; r++)
            for (int c = 0; c < patch.Columns; c++)
            {
                Vector3 rel = patch.Origin + patch.East * (c * patch.Spacing) + patch.North * (r * patch.Spacing) + patch.Up * grid[c + r * patch.Columns];
                points.Add(Ccf(state, roverPhys + rel, fixedFrame, body));
                colours.Add(new float4(0, 1, 1, 1));
            }
        if (rover.Latest is { } snap)
            foreach (WheelReport w in snap.Wheels)
            {
                if (!w.TouchingSoil && !w.TouchingRock) continue;
                points.Add(Ccf(state, roverPhys + w.ContactPoint, fixedFrame, body));
                colours.Add(w.TouchingRock ? new float4(1, 0, 1, 1) : new float4(1, 0, 0, 1));
                for (int k = 1; k <= 4; k++)
                {
                    points.Add(Ccf(state, roverPhys + w.ContactPoint + w.ContactNormal * (0.06f * k), fixedFrame, body));
                    colours.Add(new float4(1, 1, 0, 1));
                }
            }
        ProbeMarkers.Set(body, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(points),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(colours), Math.Clamp(patch.Spacing * 0.12f, 0.015f, 0.05f));
    }

    private static double3 Ccf(VehicleUpdateState state, Vector3 phys, bool fixedFrame, Celestial body)
    {
        double3 bub = state.Origin.PositionBub + new double3(phys.X, phys.Y, phys.Z);
        return fixedFrame ? bub : bub.Transform(body.GetCci2Ccf(state.Origin.Time));
    }
}
