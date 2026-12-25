using System;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The camera's Surface frame, for whatever is low over the drum's floor: up to the axis and turning with the drum, instead of
/// up from the planet far below. A kitten walks where the camera looks, so without this "ahead" goes round once in every
/// turn of the drum. A kitten keeps it up to near the axis, fading out: its jetpack holds it as the camera is. On the outside of the
/// spokes and hubs up is away from the drum.
/// The Chase frame follows what it looks at. For ships and rovers the game's own does it. A kitten that walks turns to where the camera
/// looks, so its camera takes only its up from it and swings round behind it (<see cref="TrailView"/>).
/// And the drum's floor for the game's own rule that keeps a camera out of the terrain, in every frame.
/// </summary>
internal static class CameraPatch
{
    private const double NearFloorM = 10.0;

    /// <summary>Over the end's face a kitten's view goes back to the game's between these heights, m.</summary>
    private const double DeckFadeFromM = 5.0;

    private sealed class Trail
    {
        public readonly TrailView View = new();
        public double SimTime;
        public long SeenAt;
    }

    private static readonly ConditionalWeakTable<Vehicle, Trail> Trails = [];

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
            if (!ground.Hold(camera, minimumAltitude, out Vec3 held)) return;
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
        if (referenceFrame is not (CameraReferenceFrame.Surface or CameraReferenceFrame.Chase) || DrumIndex.IsEmpty || !ParkRegistry.WalkingEnabled) return;
        if (focused is not Vehicle { IsDisposed: false } vehicle || Mod.Dims is not { } dims) return;
        bool follows = referenceFrame == CameraReferenceFrame.Chase;
        if (follows && vehicle is not KittenEva) return;
        try
        {
            if (InsideSpawner.Worker(vehicle).Bubble is not { } bubble) return;
            foreach (Vehicle drum in DrumIndex.Vehicles)
            {
                if (drum == vehicle || drum.IsDisposed || InsideSpawner.Worker(drum).Bubble != bubble || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
                ReadOnlyPhysicsStates b = vehicle.GetPhysicsStates(), d = drum.GetPhysicsStates();
                double3 from = (b.Kinematic.PositionPhys - d.Kinematic.PositionPhys).Transform(d.Kinematic.Body2Phys.Inverse());
                Vec3 at = (from - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
                doubleQuat drum2Ecl = doubleQuat.Concatenate(info.Drum2Body, drum.Body2Cce);
                if (!TryLevel(dims, drum, vehicle, at, drum2Ecl, ref __result)) return;
                if (follows) __result = Follow(vehicle, drum, __result, drum2Ecl);
                Hits.Count(ref Hits.CameraFrame);
                return;
            }
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    /// <summary>Gives a frame the up of what is under a vehicle, the floor or the end's outer face, and lets it turn with the drum.</summary>
    /// <returns>False when neither is near.</returns>
    private static bool TryLevel(DrumDims dims, Vehicle drum, Vehicle vehicle, Vec3 at, doubleQuat drum2Ecl, ref doubleQuat frame)
    {
        Cylindrical place = DrumFrame.ToCylindrical(at);
        double height = dims.FloorRadiusM - place.Radius;
        bool isKitten = vehicle is KittenEva, inside = height > 0.0 && Math.Abs(at.X) <= dims.LengthM / 2.0, overDeck = FloorStand.IsOverDeck(dims, at, out double over, out _);
        double floorShare = !inside || overDeck ? 0.0 : isKitten ? FloorStand.ViewShare(dims, place.Radius) : height < NearFloorM ? 1.0 : 0.0;
        bool inCabin = isKitten && DrumIndex.TryGet(drum, out DrumInfo info) && ElevatorControl.TryStandIn(info, dims, at, Universe.GetElapsedSeconds(), out CabinGround cabin);
        if (inCabin)
        {
            // A cabin's up is that of its floor. At the hub it turns into the deck's on the way to the door.
            // In the frame of its end, but north begins as on the floor there: along the drum to end B.
            DrumEnd end = DrumEnd.At(dims, at);
            place = DrumFrame.ToCylindrical(end.Turn(at));
            double spoke = Math.Round((place.Angle * 180.0 / Math.PI - dims.SpokePhaseDeg) * dims.SpokeCount / 360.0) * 2.0 * Math.PI / dims.SpokeCount, first = dims.SpokePhaseDeg * Math.PI / 180.0;
            Vec3 axis = new(1, 0, 0), radial = new(0, Math.Cos(spoke + first), Math.Sin(spoke + first)), deckNorth = new(0, Math.Cos(first), Math.Sin(first));
            double aside = place.Radius * Math.Sin(place.Angle - spoke - first);
            // North is as on the floor down there. On the way up it goes round to where the turn at the door makes it the deck's, or who walks out would turn on the spot.
            double hub = Math.Atan2(Vec3.Dot(deckNorth, Vec3.Cross(axis, radial)), -Vec3.Dot(deckNorth, radial));
            double risen = Math.Clamp(((dims.Elevators.RestRadiusM - place.Radius) / (dims.Elevators.RestRadiusM - dims.Elevators.TopRadiusM) - 0.03) / 0.94, 0.0, 1.0);
            double foot = end.IsTurned ? Math.PI : 0.0;
            (double sin, double cos) = Math.SinCos(foot + risen * Math.IEEERemainder(hub - foot, 2.0 * Math.PI));
            Blend(end.Turn(cos * axis + sin * Vec3.Cross(axis, radial)), end.Turn(-radial), 1.0, ref frame);
            double door = overDeck ? Math.Clamp(1.0 - (dims.Elevators.FarM - Math.Abs(aside)) / DoorM, 0.0, 1.0) : 0.0;
            if (door > 0.0) Blend(end.Turn(deckNorth), end.Turn(-axis), door, ref frame);
            return true;
        }
        // Beside a cabin the floor's up turns into the deck's on the way to the hub.
        double deckShare = isKitten ? overDeck ? Math.Clamp((FloorStand.NearDeckM - over) / (FloorStand.NearDeckM - DeckFadeFromM), 0.0, 1.0)
                : inside && ElevatorCabin.IsInShaft(dims, at) ? 1.0 : 0.0
            : overDeck && over < vehicle.BoundingSphereRadiusBody + 0.5 ? 1.0 : 0.0;
        if (deckShare > 0.0)
        {
            double spoke = dims.SpokePhaseDeg * Math.PI / 180.0;
            Blend(new Vec3(0, Math.Cos(spoke), Math.Sin(spoke)), new Vec3(Math.Sign(at.X), 0, 0), deckShare, ref frame);
        }
        if (floorShare > 0.0)
        {
            AnchorPose pose = DrumFrame.Anchor(at.X, place.Radius, place.Angle);
            Blend(pose.Axial, pose.Up, floorShare, ref frame);
        }
        return deckShare > 0.0 || floorShare > 0.0;

        // As the game's east, north, up. On the floor north is along the drum to end B.
        void Blend(Vec3 north, Vec3 up, double share, ref doubleQuat into)
        {
            doubleQuat level = doubleQuat.Concatenate(Convert.FromAxes(Vec3.Cross(north, up).ToDouble3(), north.ToDouble3(), up.ToDouble3()), drum2Ecl);
            into = share < 1.0 ? doubleQuat.Lerp(into, level, share) : level;
        }
    }

    /// <summary>The frame of a camera that goes round behind a kitten as it walks, with the up of another frame.</summary>
    private static doubleQuat Follow(Vehicle kitten, Vehicle drum, doubleQuat level, doubleQuat drum2Ecl)
    {
        doubleQuat ecl2Drum = drum2Ecl.Inverse();
        Vec3 up = double3.UnitZ.Transform(level).Transform(ecl2Drum).ToVec3(), facing = double3.UnitX.Transform(kitten.Body2Cce).Transform(ecl2Drum).ToVec3();
        Trail trail = Trails.GetOrCreateValue(kitten);
        double now = Universe.GetElapsedSeconds();
        long tick = Environment.TickCount64;
        // Not looked at for a while: from behind again.
        if (trail.SeenAt == 0 || tick - trail.SeenAt > 500) trail.View.Start(up, facing);
        else
        {
            bool walks = InsideSpawner.Worker(kitten).LocomotionState.Mode == LocomotionMode.Grounded && Readout.Of(kitten, drum).Slip > WalksFromMps;
            trail.View.Step(up, facing, kitten.OrbitView.Azimuth, walks, Math.Clamp(now - trail.SimTime, 0.0, 0.1));
        }
        (trail.SimTime, trail.SeenAt) = (now, tick);
        Vec3 ahead = trail.View.Ahead;
        return doubleQuat.Concatenate(Convert.FromAxes(ahead.ToDouble3(), Vec3.Cross(up, ahead).ToDouble3(), up.ToDouble3()), drum2Ecl);
    }

    private const double WalksFromMps = 0.3;

    /// <summary>In a cabin at the hub the camera begins to turn this far from its open side, m.</summary>
    private const double DoorM = 1.0;
}
