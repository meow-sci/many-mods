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
/// And the drum's floor for the game's own rule that keeps a camera out of the terrain, in every frame.
/// </summary>
internal static class CameraPatch
{
    private const double NearFloorM = 10.0;

    private static CameraGround? _ground;

    /// <summary>Whether the camera stays on the drum's floor. Off only for a test that shows the difference.</summary>
    public static bool GroundEnabled { get; set; } = true;

    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(OrbitController), "GetFrame2Ecl")
                     ?? throw new MissingMethodException("OrbitController.GetFrame2Ecl not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(CameraPatch), nameof(AfterGetFrame)));
        // Camera.ClampCamera asks this for every camera, after its controller has placed it, and puts the camera where it says.
        var clamp = AccessTools.DeclaredMethod(typeof(Camera), nameof(Camera.TryGetSurfaceClampPositionEcl))
                    ?? throw new MissingMethodException("Camera.TryGetSurfaceClampPositionEcl not found");
        harmony.Patch(clamp, postfix: new HarmonyMethod(typeof(CameraPatch), nameof(AfterSurfaceClamp)));
    }

    private static void AfterSurfaceClamp(Camera __instance, double minimumAltitude, ref double3 clampedPositionEcl, ref bool __result)
    {
        if (__result || DrumIndex.IsEmpty || !GroundEnabled) return;
        if (__instance.Following is not Vehicle { IsDisposed: false } focused || Mod.Dims is not { } dims) return;
        try
        {
            Hits.Count(ref Hits.CameraGround);
            if (!IsOrbiting(__instance)) return;
            CameraGround ground = _ground ??= new CameraGround(dims);
            if (!TryFindDrum(focused, ground, out Vec3 focus, out doubleQuat drum2Ecl)) return;
            Vec3 camera = focus + __instance.PositionCce.Transform(drum2Ecl.Inverse()).ToVec3();
            if (!ground.Hold(focus, camera, minimumAltitude, out Vec3 held)) return;
            clampedPositionEcl = focused.GetPositionEcl() + (held - focus).ToDouble3().Transform(drum2Ecl);
            __result = true;
            Hits.Count(ref Hits.CameraHeld);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    /// <summary>The drum a vehicle is in, not one it is part of.</summary>
    /// <param name="at">The vehicle's centre of mass in the drum's frame.</param>
    private static bool TryFindDrum(Vehicle vehicle, CameraGround ground, out Vec3 at, out doubleQuat drum2Ecl)
    {
        foreach (Vehicle drum in DrumIndex.Vehicles)
        {
            if (drum == vehicle || drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
            drum2Ecl = doubleQuat.Concatenate(info.Drum2Body, drum.Body2Cce);
            double3 from = vehicle.GetPositionEcl() - drum.GetPositionEcl() - info.CentreBody.Transform(drum.Body2Cce);
            at = from.Transform(drum2Ecl.Inverse()).ToVec3();
            if (ground.IsInside(at)) return true;
        }
        at = Vec3.Zero;
        drum2Ecl = doubleQuat.Identity;
        return false;
    }

    /// <summary>Whether this is the camera of a view, main or secondary, that circles what it looks at: not the map's, a seat's or a free one.</summary>
    private static bool IsOrbiting(Camera camera)
    {
        foreach (IGameViewport view in ViewportRegistry.GameViews)
            if (ReferenceEquals(view.BaseCamera, camera)) return view.Mode == CameraMode.Orbit;
        return false;
    }

    /// <summary>Where the main camera is in the drum that holds what it looks at, for tests.</summary>
    internal static bool TryLocate(Camera camera, out Vec3 focus, out Vec3 at)
    {
        focus = at = Vec3.Zero;
        if (camera.Following is not Vehicle { IsDisposed: false } focused || Mod.Dims is not { } dims) return false;
        if (!TryFindDrum(focused, _ground ??= new CameraGround(dims), out focus, out doubleQuat drum2Ecl)) return false;
        at = focus + camera.PositionCce.Transform(drum2Ecl.Inverse()).ToVec3();
        return true;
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
