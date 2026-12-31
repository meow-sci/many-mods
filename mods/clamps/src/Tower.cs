using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.Clamps;

internal sealed class Tower
{
    private static readonly ConditionalWeakTable<Part, Tower> Towers = new();
    internal static Tower For(Part part) => Towers.GetValue(part, static _ => new Tower());
    internal double Reach, Drop;
    internal int Horizontal, Vertical;
    private bool fitted, wasReleased;
    internal bool Routed;
    private int lastCount;
    private float lastExtension;
    private double lastScale;
    private double3 lastMount, lastOrigin;
    private Vehicle? lastVehicle;

    // KSA raises the entire assembly from this bound before creating its physics
    // body. Include both collision hulls and visible geometry, even on a tilted
    // motor or uneven legs. No invisible pad collider rides along at liftoff.
    [HarmonyPatch(typeof(PartTree), nameof(PartTree.ComputeSpawnBoundingBoxAsmb))]
    internal static class StandOff
    {
        static void Postfix(PartTree __instance, ref (double3 Min, double3 Max) __result)
        {
            foreach (var d in __instance.Modules.Get<Decoupler>())
            {
                if (d.Parent.Template.Id != Mod.Id || d.Connector.Connection == null) continue;
                __result.Min.X = Math.Min(__result.Min.X, __instance.ComputeBoundingBoxAsmb().Min.X) - HoldDown.Maximum(__instance);
                return;
            }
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
            var direction = outward.Transform(doubleQuat.CreateFromAxisAngle(up, angle));
            bool clear = true;
            foreach (var p in tree.Parts)
            {
                if (p == host || p.Template.Id == Mod.Id) continue;
                var (min, max) = p.BoundingBoxVehicleAsmb;
                if (min.X > mount.X + .44 || max.X < mount.X - .44) continue;
                var center = (min + max) * .5 - mount;
                var half = (max - min) * .5;
                var side = double3.Cross(up, direction);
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
    private double3 lastOut, lastUp;
    private doubleQuat lastRotation;

    // Keep deck hardware out of vehicle spawn, drag and picking bounds. Only
    // the head has a MeshView. Hidden bays are parked inside its backing plate.
    [HarmonyPatch(typeof(PartTreeRenderData), nameof(PartTreeRenderData.EnsureBuilt))]
    internal static class Draw
    {
        static void Prefix(PartTree inTree)
        {
            foreach (var d in inTree.Modules.Get<Decoupler>())
            {
                var part = d.Parent;
                if (part.Template.Id == Mod.Id && part.SubParts.Length >= 5)
                    For(part).Fit(part, inTree, d.Connector.Connection?.OtherPart(part));
            }
        }
    }

    private void Fit(Part part, PartTree tree, Part? host)
    {
        var v = Program.Editor == null ? tree.OwningVehicle : null;
        bool released = v != null && host == null && tree.Count == 1;
        var up = double3.UnitX;
        var mount = part.PositionVehicleAsmb;
        doubleQuat body = doubleQuat.Identity;
        double3 position = default;
        if (v != null)
        {
            v.GetPhysicsStates().GetStatesCcf(out position, out _, out body);
            if (position.LengthSquared() > 1)
                up = position.Normalized().Transform(body.Inverse());
        }

        var q = part.Asmb2VehicleAsmb;
        var modules = part.Modules.Get<HoldDown>();
        if (modules.IsEmpty) return;
        float extension = modules[0].Settings.Horizontal;
        double scale = Math.Max(.001, part.ScaleTotal.X);
        // Avoid terrain queries and the radial search on every draw of a
        // stationary flight tree. Fuel consumption only shifts the COM.
        var origin = v == null ? default : position - v.CenterOfMassAsmb.Transform(body);
        if (fitted && v != null && lastVehicle == v && tree.Count == lastCount && lastExtension == extension && lastScale == scale &&
            released == wasReleased && lastMount == mount && lastRotation == q &&
            (origin - lastOrigin).LengthSquared() < 1e-6 &&
            (up.Transform(q.Inverse()) - lastUp).LengthSquared() < 1e-10) return;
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
        if (released && fitted)
            outward = lastOut.Transform(q);
        else if (host != null)
        {
            var radial = outward;
            outward = Route(tree, host, mount, outward, up);
            Routed = double3.Dot(radial, outward) < .999;
        }
        double reach = released && fitted ? Reach : 2.55;
        double floor = mount.X - 2.4;
        if (!released)
        {
            floor = double.MaxValue;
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
        }
        if (!released || !fitted) reach += extension;
        var drop = Math.Max(.88, mount.X - floor + HoldDown.Maximum(tree));
        if (v?.Parent is Celestial planet && position.LengthSquared() > 1)
        {
            var tip = position + (mount + outward * reach - v.CenterOfMassAsmb).Transform(body);
            double height = Anchor.Height(planet, tip);
            if (double.IsFinite(height) && height < 1000) drop = Math.Max(.88, height);
        }
        var localOut = outward.Transform(q.Inverse());
        var localUp = up.Transform(q.Inverse());
        if (!scaleChanged && fitted && Math.Abs(drop - Drop) < .0005 && Math.Abs(reach - Reach) < .002 &&
            (localOut - lastOut).LengthSquared() < 1e-9 && (localUp - lastUp).LengthSquared() < 1e-9 &&
            lastRotation == q && wasReleased == released) return;
        Reach = reach;
        Drop = drop;
        lastUp = localUp;
        lastOut = localOut;
        lastRotation = q;
        fitted = true;
        wasReleased = released;

        var side = double3.Cross(localUp, localOut).Normalized();
        var frame = doubleQuat.CreateFromRotationMatrix(new double4x4(
            localUp.X, localUp.Y, localUp.Z, 0, side.X, side.Y, side.Z, 0,
            -localOut.X, -localOut.Y, -localOut.Z, 0, 0, 0, 0, 1));
        var boom = doubleQuat.CreateFromAxisAngle(side, Math.PI / 2) * frame;
        var elbow = reach * localOut;
        // The shoe withdraws to the mast so a wider lower stage can pass.
        double retract = released ? reach - .96 : 0;
        var parts = part.SubParts;
        Place(parts[0], localOut * retract, frame, 1);
        if (released) parts[0].Scale = new double3(1, 1, .5);
        Place(parts[1], elbow, frame, 1);
        Place(parts[2], elbow - localUp * drop, frame, 1);

        double run = reach - 1.53;
        double rise = drop - .77;
        int capacity = parts.Length - 3;
        // Share the instance budget proportionally on very large vehicles.
        double pitch = Math.Max(1.25, (rise + (released ? 0 : run)) / capacity);
        Horizontal = released ? 0 : Math.Clamp((int)Math.Round(run / pitch), 1, capacity - 1);
        Vertical = Math.Clamp((int)Math.Round(rise / pitch), 1, capacity - Horizontal);
        int slot = 3;
        for (int i = 0; i < Horizontal; i++)
            Place(parts[slot++], localOut * (1.10 + i * run / Horizontal), boom, run / Horizontal / 1.25);
        for (int i = 0; i < Vertical; i++)
            Place(parts[slot++], elbow - localUp * (drop - .39 - i * rise / Vertical), frame, rise / Vertical / 1.25);
        while (slot < parts.Length)
            Place(parts[slot++], localOut * (.05 + retract), frame, .001, .001);

        // The UI and clearance solver operate in metres. Compensate for the
        // editor's uniform parent scale so the shoe still lands on the deck.
        if (scale != 1)
            foreach (var piece in parts)
            {
                piece.PositionParentAsmb /= scale;
                piece.Scale /= scale;
            }
    }

    private static void Place(Part piece, double3 origin, doubleQuat rotation, double length, double width = 1)
    {
        piece.PositionParentAsmb = origin;
        piece.Asmb2ParentAsmb = rotation;
        piece.Scale = new double3(length, width, width);
    }
}
