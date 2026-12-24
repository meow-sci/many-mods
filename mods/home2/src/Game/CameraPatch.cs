using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The camera's Surface frame, for whatever is low over the drum's floor: up to the axis and turning with the drum, instead of
/// up from the planet far below. A kitten walks where the camera looks, so without this "ahead" goes round once in every
/// turn of the drum. A kitten keeps it up to near the axis, fading out: its jetpack holds it as the camera is. The Chase frame is
/// left alone: it turns with the kitten here as on a planet.
/// </summary>
internal static class CameraPatch
{
    private const double NearFloorM = 10.0;

    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(OrbitController), "GetFrame2Ecl")
                     ?? throw new MissingMethodException("OrbitController.GetFrame2Ecl not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(CameraPatch), nameof(AfterGetFrame)));
    }

    private static void AfterGetFrame(IFollowable focused, CameraReferenceFrame referenceFrame, ref doubleQuat __result)
    {
        if (referenceFrame != CameraReferenceFrame.Surface || DrumIndex.IsEmpty || !ParkRegistry.WalkingEnabled) return;
        if (focused is not Vehicle { IsDisposed: false } vehicle || Mod.Dims is not { } dims) return;
        try
        {
            if (InsideSpawner.Worker(vehicle).Bubble is not { } bubble) return;
            foreach (Vehicle drum in DrumIndex.Vehicles)
            {
                if (drum == vehicle || drum.IsDisposed || InsideSpawner.Worker(drum).Bubble != bubble || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
                ReadOnlyPhysicsStates b = vehicle.GetPhysicsStates(), d = drum.GetPhysicsStates();
                double3 from = (b.Kinematic.PositionPhys - d.Kinematic.PositionPhys).Transform(d.Kinematic.Body2Phys.Inverse());
                Vec3 at = (from - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
                Cylindrical place = DrumFrame.ToCylindrical(at);
                double height = dims.FloorRadiusM - place.Radius;
                double share = vehicle is KittenEva ? FloorStand.ViewShare(dims, place.Radius) : height < NearFloorM ? 1.0 : 0.0;
                if (!(height > 0.0 && share > 0.0) || Math.Abs(at.X) > dims.LengthM / 2.0) return;
                AnchorPose pose = DrumFrame.Anchor(at.X, place.Radius, place.Angle);
                // As the game's east, north, up: north is along the drum to its open end.
                doubleQuat frame2Drum = Convert.FromAxes(Vec3.Cross(pose.Axial, pose.Up).ToDouble3(), pose.Axial.ToDouble3(), pose.Up.ToDouble3());
                doubleQuat floor = doubleQuat.Concatenate(doubleQuat.Concatenate(frame2Drum, info.Drum2Body), drum.Body2Cce);
                __result = share < 1.0 ? doubleQuat.Lerp(__result, floor, share) : floor;
                Hits.Count(ref Hits.CameraFrame);
                return;
            }
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }
}
