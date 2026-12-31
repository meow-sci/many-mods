using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using RenderCore;

namespace MeowSci.Clamps;

// One native scenery record per released tower. No vehicle, physics state,
// active flight plan or companion file is required to restore it.
[XmlType("ClampsPad")]
public sealed class PadData : ClutterEcotypeSaveData
{
    public double3 Site, Foot, Up, Outward;
    [XmlAttribute] public double Length;
    [XmlAttribute] public double Height;
    [XmlAttribute] public double ReleasedAt;
}

internal sealed class Pad
{
    private static readonly List<Pad> All = [];
    private readonly Celestial planet;
    private readonly PartTree tree;
    private readonly Tower tower;
    private readonly PadData data;
    private readonly doubleQuat frame;
    private readonly double duration;
    private bool settled;
    private const double Stop = Math.PI / 4;

    private Pad(Celestial body, PartTree parts, PadData pose)
    {
        planet = body;
        tree = parts;
        data = pose;
        var up = data.Up.Normalized();
        frame = Tower.Frame(up, (data.Outward - up * double3.Dot(data.Outward, up)).Normalized());
        duration = Math.Clamp(.34 * Math.Sqrt(data.Height), .65, 4);
        tower = tree.Root.Modules.Get<HoldDown>()[0].Tower;
        Animate(Universe.GetElapsedTime().Seconds());
    }

    private void Animate(double now)
    {
        if (settled) return;
        double t = Math.Max(0, now - data.ReleasedAt) / duration;
        // Initial push off vertical, accelerating into the stop, then one
        // small damped rebound. Absolute simulation time also handles warp.
        double angle = Stop;
        if (t < 1) angle *= t * (.32 + .68 * t);
        else if (t < 1.2)
        {
            double bounce = (t - 1) * 5;
            angle -= .027 * Math.Sin(Math.PI * bounce) * (1 - bounce);
        }
        tower.Swing(tree.Root, data, angle);
        settled = t >= 1.2;
    }

    [HarmonyPatch(typeof(Celestial), nameof(Celestial.UpdateRenderData))]
    private static class Render
    {
        static void Postfix(Celestial __instance, IViewport viewport, int frameIndex)
        {
            if (All.Count == 0 || Program.Editor != null) return;
            doubleQuat rotation = default;
            double3 center = default;
            bool initialized = false;
            foreach (var pad in All)
            {
                if (pad.planet != __instance) continue;
                if (!initialized)
                {
                    rotation = __instance.GetCcf2Cce();
                    center = viewport.GetCamera().GetPositionEgo(__instance);
                    initialized = true;
                }
                var origin = center + pad.data.Foot.Transform(rotation);
                if (origin.LengthSquared() > 10000 * 10000) continue;
                pad.Animate(Universe.GetElapsedTime().Seconds());
                var matrix = double4x4.CreateFromQuaternion(pad.frame.Concatenate(rotation)) *
                             double4x4.CreateTranslation(origin);
                pad.tree.UpdateRenderData(in matrix, false, viewport, frameIndex);
            }
        }
    }

    // Follow the rocket half of KSA's zero-impulse split. Transfer only an
    // attached leaf, never swallow a player payload or an entire vehicle.
    [HarmonyPatch(typeof(Decoupler), nameof(Decoupler.Decouple))]
    private static class Release
    {
        static bool Prefix(Decoupler __instance)
        {
            var part = __instance.Parent;
            if (part.Template.Id != Mod.Id || part.TreeParent == null || part.TreeChildren.Count != 0 ||
                __instance.Connector.Connection is not { } joint || part.Tree?.OwningVehicle is not { } v ||
                v.Parent is not Celestial body) return true;
            var tower = part.Modules.Get<HoldDown>()[0].Tower;
            var data = tower.Capture(part, v, body);
            var com = v.CenterOfMassAsmb;
            var before = v.GetPhysicsStates();
            var position = before.Kinematic.PositionPhys;
            var velocity = before.Kinematic.VelocityPhys;
            var rotation = before.Kinematic.Body2Phys;
            if (!v.Parts.Split(part, recomputeDerivedData: false)) return true;
            joint.Disconnect();
            Part.PartitionSymmetryLinksByTree(part);
            v.UpdateVehicleConfiguration();
            var shift = v.CenterOfMassAsmb - com;
            var states = v.GetPhysicsStatesMutable();
            states.Kinematic.PositionPhys = position + shift.Transform(rotation);
            states.Kinematic.VelocityPhys = velocity + double3.Cross(v.BodyRates, shift).Transform(rotation);
            states.Props.SetOnRails(isOnRails: false);
            v.SetFlightPlan(new FlightPlan(states.ComputeOrbit(v.OrbitColor), v.Hash));
            v.UpdatePerFrameData();
            v.Parts.BeginBulkChange();
            v.Parts.ResetStaging();
            v.Parts.SequenceList.RemoveSpentSequences();
            v.Parts.EndBulkChange();

            var tree = part.Tree;
            tree.SetRootPose(double3.Zero, doubleQuat.Identity);
            part.Scale = double3.One;
            All.Add(new Pad(body, tree, data));
            return false;
        }
    }

    // A preview or teleport can also compute a launch pose. Only consume the
    // matching orbit after KSA actually creates a new vehicle from that pose.
    private sealed record Site(Celestial Body, double3 Position);
    private static readonly ConditionalWeakTable<Orbit, Site> Pending = new();

    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.GetInitialKinematicStateForLocation))]
    private static class Locate
    {
        static void Postfix(Celestial celestial, double latitude, double longitude, Vehicle.InitialKinematicState __result)
        {
            var center = celestial.MeanRadius * celestial.GetDirCcfFromLatLon(latitude, longitude);
            Pending.AddOrUpdate(__result.Orbit, new Site(celestial, center));
        }
    }

    [HarmonyPatch(typeof(Vehicle), nameof(Vehicle.CreateVehicle), [typeof(CelestialSystem), typeof(doubleQuat),
        typeof(double3), typeof(IParentBody), typeof(string), typeof(Part), typeof(Orbit)])]
    private static class Launch
    {
        static void Postfix(Orbit orbit)
        {
            if (orbit == null || !Pending.TryGetValue(orbit, out var site)) return;
            Pending.Remove(orbit);
            // XML rounds vectors to four decimals. Compare in metres, since
            // rounding a unit direction can introduce hundreds of metres of error.
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i].planet == site.Body && (All[i].data.Site - site.Position).LengthSquared() <= 20 * 20)
                    Remove(i);

            // Older builds left single-part towers on rails. Only retire
            // those standalone clamps at this site, never a held rocket.
            foreach (var (vehicle, anchor) in Anchor.Held)
            {
                if (vehicle.IsDisposed || anchor.Body != site.Body || vehicle.Parts.Count != 1 ||
                    vehicle.Parts.Root.Template.Id != Mod.Id) continue;
                var point = anchor.Origin.Normalized() * site.Body.MeanRadius;
                if ((point - site.Position).LengthSquared() <= 20 * 20)
                    InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = vehicle, Recovered = true });
            }
        }
    }

    private static void Remove(int index)
    {
        All[index].tree.Dispose();
        All.RemoveAt(index);
    }

    [HarmonyPatch(typeof(CelestialSystem), nameof(CelestialSystem.DestroyAllVehicles))]
    private static class Reset
    {
        static void Prefix() => Clear();
    }

    internal static void Clear()
    {
        while (All.Count > 0) Remove(All.Count - 1);
        Pending.Clear();
    }

    [HarmonyPatch(typeof(CelestialSystem), nameof(CelestialSystem.SerializeSave))]
    private static class Save
    {
        static void Postfix(CelestialSystemData __result)
        {
            foreach (var pad in All) __result.GroundClutter.Add(pad.data);
        }
    }

    [HarmonyPatch(typeof(CelestialSystem), nameof(CelestialSystem.DeserializeSave))]
    private static class Load
    {
        static void Prefix(CelestialSystem __instance, CelestialSystemData system)
        {
            Clear();
            for (int i = system.GroundClutter.Count - 1; i >= 0; i--)
            {
                if (system.GroundClutter[i] is not PadData data) continue;
                system.GroundClutter.RemoveAt(i);
                if (__instance.Get(data.CelestialId) is not Celestial body ||
                    !double.IsFinite(data.Height + data.Length + data.Foot.LengthSquared() + data.ReleasedAt) ||
                    data.Height < .88 || data.Length < 2.55 ||
                    !(double3.Cross(data.Up, data.Outward).LengthSquared() is > .99 and < 1.01)) continue;
                var part = new Part(Mod.Id, ModLibrary.Get<PartTemplate>(Mod.Id));
                All.Add(new Pad(body, part.CreateOwnTree(), data));
            }
        }
    }

    [AgentCommand("clamps.pads", Summary = "Inspect scenery, hinge angle and independent clamp vehicles.")]
    internal static object Status()
    {
        int vehicles = 0;
        foreach (var obj in Universe.CurrentSystem!.All.AsSpan())
            if (obj is Vehicle v && v.Parts.Count == 1 && v.Parts.Root.Template.Id == Mod.Id) vehicles++;
        return new { count = All.Count, vehicles, pads = All.Select(p => new
        {
            body = p.planet.Id, angle = p.tower.Angle * 180 / Math.PI, p.data.Length, p.data.Height,
            arm = (p.tree.Root.SubParts[1].PositionParentAsmb - p.tree.Root.SubParts[0].PositionParentAsmb).Length(),
            foot = p.tree.Root.SubParts[2].PositionParentAsmb.Length(),
            pivot = p.tree.Root.SubParts[^1].PositionParentAsmb.X,
            error = Math.Abs((p.tree.Root.SubParts[1].PositionParentAsmb - p.tree.Root.SubParts[0].PositionParentAsmb).Length() - p.data.Length)
        }).ToArray() };
    }
}
