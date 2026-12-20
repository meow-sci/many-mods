using System.Numerics;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Moves the rovers' wheels, arms and steering on screen as the solver left them (docs/rovers/integration.md, "Looks"):
/// once a frame, before the game's render data is gathered, every rover with a rig gets its sub-parts
/// set from the latest snapshot. A rover whose snapshot did not change is left alone. Main thread with workers joined.
/// </summary>
internal static class Poser
{
    /// <summary>Frames that posed at least one rover, and sub-parts written in the last one, for rover.state.</summary>
    public static long Frames;
    public static int LastWritten;

    /// <summary>Makes the plan for a rover's rig from its parts' sub-parts (their keys and template rests).</summary>
    public static PosePlan? Plan(RoverInstance rover, PartCatalogue catalogue)
    {
        if (rover.Rig is not { } rig || rover.RigLayout is not { } layout) return null;
        ReadOnlySpan<Part> parts = rover.Vehicle.Parts.Parts;
        var rests = new List<SubPartRest>?[parts.Length];
        for (int p = 0; p < parts.Length; p++)
        {
            List<TransformDataReference<SubPartTemplate>> templates = parts[p].Template.SubPartInstances;
            int n = Math.Min(templates.Count, parts[p].SubParts.Length);
            if (n == 0) continue;
            var list = new List<SubPartRest>(n);
            for (int s = 0; s < n; s++)
            {
                TransformDataReference<SubPartTemplate> t = templates[s];
                double3 at = t.Transform?.PositionValue ?? double3.Zero;
                doubleQuat turn = t.Transform?.RotationValue ?? doubleQuat.Identity;
                list.Add(new SubPartRest(t.Key, new Vector3((float)at.X, (float)at.Y, (float)at.Z),
                    new Quaternion((float)turn.X, (float)turn.Y, (float)turn.Z, (float)turn.W)));
            }
            rests[p] = list;
        }
        return PosePlan.Build(rig, layout, rover.Layout.Parts, rover.RigCentreOfMass, catalogue, p => (uint)p < (uint)rests.Length ? rests[p] : null);
    }

    /// <summary>Runs after <c>Universe.ApplyVehicleSolvers</c>, before KSA reads these transforms in its next worker step.</summary>
    public static void Frame(RoverRegistry registry, PartCatalogue catalogue)
    {
        try
        {
            int written = 0;
            foreach (RoverInstance rover in registry.Rovers)
            {
                if (rover.Vehicle.IsDisposed || rover.Rig is not { } rig || rover.Pose is not { } pose) continue;
                if (rover.Latest is not { Solved: true } snap || snap.Step == rover.PosedStep) continue;
                PosePlan? plan = rover.Looks;
                if (plan == null || rover.LooksFor != rover.Signature)
                {
                    rover.Looks = plan = Plan(rover, catalogue);
                    rover.LooksFor = rover.Signature;
                    if (plan == null) continue;
                }
                rover.PosedStep = snap.Step;
                pose.Update(snap.Q, snap.Steer);
                plan.Pose(pose, rig, snap.SpinAngle);
                ReadOnlySpan<Part> parts = rover.Vehicle.Parts.Parts;
                int marked = -1;
                foreach (ref PoseItem it in plan.Items)
                {
                    float rotationSquared = it.Rotation.LengthSquared();
                    if (!float.IsFinite(it.Position.LengthSquared()) || !(rotationSquared > 0) || !float.IsFinite(rotationSquared)) continue;
                    if ((uint)it.Part >= (uint)parts.Length) continue;
                    ReadOnlySpan<Part> subs = parts[it.Part].SubParts;
                    if ((uint)it.Sub >= (uint)subs.Length) continue;
                    Part sub = subs[it.Sub];
                    sub.PositionParentAsmb = new double3(it.Position.X, it.Position.Y, it.Position.Z);
                    sub.Asmb2ParentAsmb = new doubleQuat(it.Rotation.X, it.Rotation.Y, it.Rotation.Z, it.Rotation.W);
                    // The setters invalidate KSA's lazy caches with NaNs. Populate the collider transforms here
                    // so the physics and render workers don't race to initialise them after dispatch.
                    _ = sub.PositionVehicleAsmb;
                    _ = sub.Asmb2VehicleAsmb;
                    written++;
                    // The game's colliders on a moved sub-part go with it, as a keyframe animation has them: the game rebuilds
                    // the body's compound before its next step (ConstraintSim.UpdateShape). Left at the build pose, a wheel's hub
                    // stood on the ground or a rock wherever the suspension had lifted the wheel by more than 0.65 of its radius.
                    if (it.Part != marked)
                    {
                        marked = it.Part;
                        foreach (ref ColliderModule collider in parts[it.Part].FullPart.SubtreeModules.Get<ColliderModule>())
                            collider.NeedsColliderUpdate = true;
                    }
                }
            }
            if (written > 0)
            {
                Frames++;
                LastWritten = written;
            }
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
    }
}
