using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.Clamps;

internal sealed class Tower
{
    // Editing can move a booster without changing the part count. Compare its
    // actual bounds once per tree, instead of searching every bearing on each draw.
    private sealed class EditorBounds
    {
        private (uint Id, double3 Min, double3 Max)[] previous = [];
        private int count;

        internal bool Changed(ReadOnlySpan<Part> parts)
        {
            bool changed = count != parts.Length;
            count = parts.Length;
            if (count > previous.Length) Array.Resize(ref previous, Math.Max(count, previous.Length * 2));
            for (int i = 0; i < count; i++)
            {
                var (lo, hi) = parts[i].BoundingBoxVehicleAsmb;
                ref var old = ref previous[i];
                if (old.Id == parts[i].InstanceId && old.Min == lo && old.Max == hi) continue;
                old = (parts[i].InstanceId, lo, hi);
                changed = true;
            }
            return changed;
        }
    }

    private static readonly ConditionalWeakTable<PartTree, EditorBounds> EditorTrees = new();
    private EditorBounds? lastEditor;
    private float lastGap;
    private uint? lastHost;
    internal double Reach, Drop;
    internal int Horizontal, Vertical;
    private bool fitted, scenery;
    private const double Pin = .63;
    internal double Angle { get; private set; } = -1;
    internal bool Routed;
    private int lastCount;
    private float lastExtension;
    private double lastScale;
    private double3 lastMount, lastOrigin, lastOut, lastUp;
    private doubleQuat lastRotation;
    private Vehicle? lastVehicle;

    // KSA raises the entire assembly from this bound before creating its physics
    // body. Include both collision hulls and visible geometry, even on a tilted
    // motor or uneven legs. No invisible pad collider rides along at liftoff.
    [HarmonyPatch(typeof(PartTree), nameof(PartTree.ComputeSpawnBoundingBoxAsmb))]
    internal static class StandOff
    {
        static void Postfix(PartTree __instance, ref (double3 Min, double3 Max) __result)
        {
            float gap = HoldDown.Maximum(__instance);
            if (gap > 0)
                __result.Min.X = Math.Min(__result.Min.X, __instance.ComputeBoundingBoxAsmb().Min.X) - gap;
        }
    }

    // Try the surface normal first. A rail or booster at the same height can
    // block the arm itself, so fan out in both directions over the horizontal
    // plane. The earliest clear bearing keeps symmetric layouts repeatable.
    private static double3 Route(PartTree tree, Part? host, double3 mount, double3 outward, double3 up)
    {
        for (int i = 0; i <= 30; i++)
        {
            double angle = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1) * Math.PI / 36;
            var direction = i == 0 ? outward : outward.Transform(doubleQuat.CreateFromAxisAngle(up, angle));
            var side = double3.Cross(up, direction);
            bool clear = true;
            foreach (var p in tree.Parts)
            {
                if (p == host || p.Template.Id == Mod.Id) continue;
                var (min, max) = p.BoundingBoxVehicleAsmb;
                if (min.X > mount.X + .44 || max.X < mount.X - .44) continue;
                var center = (min + max) * .5 - mount;
                var half = (max - min) * .5;
                if (double3.Dot(center, direction) + Extent(half, direction) < .12 ||
                    Math.Abs(double3.Dot(center, side)) > Extent(half, side) + .44) continue;
                clear = false;
                break;
            }
            if (clear) return direction;
        }
        return outward;
    }

    private static double Extent(double3 half, double3 axis) =>
        half.X * Math.Abs(axis.X) + half.Y * Math.Abs(axis.Y) + half.Z * Math.Abs(axis.Z);

    // Keep deck hardware out of vehicle spawn, drag and picking bounds. Only
    // the head has a MeshView. Hidden bays are parked inside its backing plate.
    [HarmonyPatch(typeof(PartTreeRenderData), nameof(PartTreeRenderData.EnsureBuilt))]
    internal static class Draw
    {
        static void Prefix(PartTree inTree, ulong inFrameCount, ulong ____builtFrame)
        {
            // Mirror EnsureBuilt's own guard for additional viewports.
            if (inFrameCount == ____builtFrame || !HoldDown.TryGetFrom(inTree.States, out var list) ||
                list.NumModules == 0 || list.Modules[0].Tower.scenery) return;
            var v = Program.Editor == null ? inTree.OwningVehicle : null;
            var up = double3.UnitX;
            var body = doubleQuat.Identity;
            double3 origin = default;
            EditorBounds? editor = null;
            bool changed = false;
            float gap = HoldDown.Maximum(list);
            if (v != null)
            {
                v.GetPhysicsStates().GetStatesCcf(out var position, out _, out body);
                if (position.LengthSquared() > 1)
                    up = position.Normalized().Transform(body.Inverse());
                origin = position - v.CenterOfMassAsmb.Transform(body);
            }
            else
            {
                editor = EditorTrees.GetValue(inTree, static _ => new EditorBounds());
                changed = editor.Changed(inTree.Parts);
            }
            foreach (var entry in list.ModulesAndStates)
            {
                var part = entry.Module.Parent;
                if (part.SubParts.Length < 6) continue;
                var host = part.Connectors[0].Connection?.OtherPart(part);
                var tower = entry.Module.Tower;
                if (tower.fitted && !changed && tower.lastEditor == editor && tower.lastGap == gap &&
                    tower.lastHost == host?.InstanceId && tower.lastVehicle == v && tower.lastCount == inTree.Count &&
                    tower.lastExtension == entry.State.Horizontal && tower.lastScale == part.ScaleTotal.X &&
                    tower.lastMount == part.PositionVehicleAsmb && tower.lastRotation == part.Asmb2VehicleAsmb &&
                    (origin - tower.lastOrigin).LengthSquared() < 1e-6 &&
                    (up.Transform(tower.lastRotation.Inverse()) - tower.lastUp).LengthSquared() < 1e-10) continue;
                tower.lastEditor = editor;
                tower.lastGap = gap;
                tower.lastHost = host?.InstanceId;
                tower.Fit(part, inTree, host, v, origin, body, up, entry.State.Horizontal);
            }
        }
    }

    private void Fit(Part part, PartTree tree, Part? host, Vehicle? v, double3 origin, doubleQuat body, double3 up, float extension)
    {
        var mount = part.PositionVehicleAsmb;
        var q = part.Asmb2VehicleAsmb;
        double scale = Math.Max(.001, part.ScaleTotal.X);
        lastVehicle = v;
        lastExtension = extension;
        bool scaleChanged = lastScale != scale;
        lastScale = scale;
        lastCount = tree.Count;
        lastMount = mount;
        lastOrigin = origin;
        var outward = (-double3.UnitZ).Transform(q);
        outward -= up * double3.Dot(outward, up);
        if (outward.LengthSquared() < 1e-8) outward = double3.UnitY.Transform(q);
        outward = outward.Normalized();
        if (host != null)
        {
            var radial = outward;
            outward = Route(tree, host, mount, outward, up);
            Routed = double3.Dot(radial, outward) < .999;
        }
        double reach = 2.55;
        double floor = double.MaxValue;
        foreach (var other in tree.Parts)
        {
            if (other.Template.Id == Mod.Id) continue;
            var (lo, hi) = other.BoundingBoxVehicleAsmb;
            if (lo.X > hi.X) continue;
            floor = Math.Min(floor, lo.X);
            // Support of the vehicle AABB along this clamp's own radial axis.
            var corner = new double3(outward.X >= 0 ? hi.X : lo.X,
                outward.Y >= 0 ? hi.Y : lo.Y, outward.Z >= 0 ? hi.Z : lo.Z);
            reach = Math.Max(reach, double3.Dot(corner - mount, outward) + 1.06);
        }
        if (floor == double.MaxValue) floor = mount.X - 2.4;
        reach += extension;
        var drop = Math.Max(.88, mount.X - floor + lastGap);
        if (v?.Parent is Celestial planet && origin.LengthSquared() > 1)
        {
            var tip = origin + (mount + outward * reach).Transform(body);
            double height = Anchor.Height(planet, tip);
            if (double.IsFinite(height) && height < 1000) drop = Math.Max(.88, height);
        }
        var localOut = outward.Transform(q.Inverse());
        var localUp = up.Transform(q.Inverse());
        if (!scaleChanged && fitted && Math.Abs(drop - Drop) < .0005 && Math.Abs(reach - Reach) < .002 &&
            (localOut - lastOut).LengthSquared() < 1e-9 && (localUp - lastUp).LengthSquared() < 1e-9 &&
            lastRotation == q) return;
        Reach = reach;
        Drop = drop;
        lastUp = localUp;
        lastOut = localOut;
        lastRotation = q;
        fitted = true;
        Pose(part, reach * localOut - drop * localUp, localUp, localOut, scale, 0);
    }

    // Take the final fit before separation, even when the vehicle is off screen.
    internal PadData Capture(Part part, Vehicle v, Celestial planet)
    {
        v.GetPhysicsStates().GetStatesCcf(out var position, out _, out var attitude);
        var origin = position - v.CenterOfMassAsmb.Transform(attitude);
        var up = position.Normalized().Transform(attitude.Inverse());
        var host = part.Connectors[0].Connection?.OtherPart(part);
        lastGap = HoldDown.Maximum(v.Parts);
        Fit(part, v.Parts, host, v, origin, attitude, up, part.Modules.Get<HoldDown>()[0].Settings.Horizontal);
        var outward = lastOut.Transform(part.Asmb2VehicleAsmb);
        var basePoint = part.PositionVehicleAsmb + outward * Reach - up * Drop;
        return new PadData
        {
            CelestialId = planet.Id, EcotypeId = Mod.Id, Site = position.Normalized() * planet.MeanRadius,
            Foot = origin + basePoint.Transform(attitude), Up = up.Transform(attitude),
            Outward = outward.Transform(attitude), Length = Reach, Height = Drop,
            ReleasedAt = Universe.GetElapsedTime().Seconds()
        };
    }

    internal void Swing(Part part, PadData data, double angle)
    {
        if (scenery && angle == Angle) return;
        scenery = true;
        lastVehicle = null;
        lastEditor = null;
        Reach = data.Length;
        Drop = data.Height;
        Pose(part, double3.Zero, double3.UnitX, -double3.UnitZ, 1, angle);
    }

    internal static doubleQuat Frame(double3 up, double3 outward)
    {
        var side = double3.Cross(up, outward).Normalized();
        return doubleQuat.CreateFromRotationMatrix(new double4x4(
            up.X, up.Y, up.Z, 0, side.X, side.Y, side.Z, 0,
            -outward.X, -outward.Y, -outward.Z, 0, 0, 0, 0, 1));
    }

    private void Pose(Part part, double3 foot, double3 up, double3 outward, double scale, double angle)
    {
        var parts = part.SubParts;
        var side = double3.Cross(up, outward).Normalized();
        var pivot = foot + Pin * up;
        Place(parts[2], foot, Frame(up, outward), 1);
        if (angle != 0)
        {
            var rotation = doubleQuat.CreateFromAxisAngle(side, angle);
            up = up.Transform(rotation);
            outward = outward.Transform(rotation);
        }
        var frame = Frame(up, outward);
        var boom = doubleQuat.CreateFromAxisAngle(side, Math.PI / 2) * frame;
        var elbow = pivot + up * (Drop - Pin);
        var head = elbow - Reach * outward;
        Place(parts[0], head, frame, 1);
        Place(parts[1], elbow, frame, 1);
        Place(parts[^1], pivot, frame, 1);

        double run = Reach - 1.53;
        double rise = Math.Max(.01, Drop - Pin - .75);
        int capacity = parts.Length - 4;
        double pitch = Math.Max(1.25, (rise + run) / capacity);
        Horizontal = Math.Clamp((int)Math.Round(run / pitch), 1, capacity - 1);
        Vertical = Math.Clamp((int)Math.Round(rise / pitch), 1, capacity - Horizontal);
        int slot = 3;
        for (int i = 0; i < Horizontal; i++)
            Place(parts[slot++], head + outward * (1.10 + i * run / Horizontal), boom, run / Horizontal / 1.25);
        for (int i = 0; i < Vertical; i++)
            Place(parts[slot++], pivot + up * (.37 + i * rise / Vertical), frame, rise / Vertical / 1.25);
        // Spare bays stay inside the stationary base throughout the swing.
        if (!scenery || Angle <= 0)
            while (slot < parts.Length - 1)
                Place(parts[slot++], foot + .12 * (scenery ? double3.UnitX : up), doubleQuat.Identity, .001, .001, .001);
        Angle = angle;

        // Each setter invalidates KSA's render transforms, even for a parked
        // bay. Apply the final scaled pose once and only write changed fields.
        void Place(Part piece, double3 offset, doubleQuat rotation, double length, double width = 1, double depth = 1)
        {
            var position = offset / scale;
            var size = new double3(length, width, depth) / scale;
            if (piece.PositionParentAsmb != position) piece.PositionParentAsmb = position;
            if (piece.Asmb2ParentAsmb != rotation) piece.Asmb2ParentAsmb = rotation;
            if (piece.Scale != size) piece.Scale = size;
        }
    }
}
