using System.Numerics;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers.Game.Tests;

/// <summary>The arithmetic between the game's body and the solver, test drives, and the next map dropped on a turn back.</summary>
internal static class HandOverTests
{
    public static (string, Action)[] All =>
    [
        ("The rover frame reaches the physics frame through the vehicle's", Rover_frame_through_vehicle),
        ("Inertia comes back from the body's inverse and turns as the rig builder turns it", Inertia_round_trip),
        ("Body force and torque become the accelerations the game's callback adds", Accelerations_as_the_game),
        ("A loose body's angular impulse moves from the piece to the body's centre", Angular_impulse_moves_to_centre),
        ("A boulder hit reports the closing speed's energy, and nothing when moving away", Hit_energy),
        ("A test drive ends legs by time or by distance", Drive_legs),
        ("Turning back before the hand-over drops the half-made next map", Turn_back_drops_next_map),
    ];

    private static void Rover_frame_through_vehicle()
    {
        // The core lies turned 90 degrees about the vehicle's X; the body is turned 90 degrees about the physics Y.
        Quaternion frame = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Quaternion body = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        Quaternion both = HandOver.RoverToPhysics(body, frame);
        foreach (Vector3 axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            Vector3 stepwise = Vector3.Transform(Vector3.Transform(axis, frame), body);
            Check.Near($"rover axis {axis} in the physics frame", Vector3.Distance(Vector3.Transform(axis, both), stepwise), 0, 1e-6);
        }
    }

    private static void Inertia_round_trip()
    {
        Matrix4x4 inertia = HandOver.Symmetric(40, 3, 55, -2, 1.5f, 70);
        Check.True(Matrix4x4.Invert(inertia, out Matrix4x4 inverse), "a craft's inertia inverts");
        Check.True(HandOver.InertiaFromInverse(inverse, out Matrix4x4 back), "and back");
        Check.Near("XX back", back.M11, 40, 1e-3);
        Check.Near("XY back", back.M12, 3, 1e-3);
        Check.Near("ZZ back", back.M33, 70, 1e-3);
        Check.True(!HandOver.InertiaFromInverse(default, out _), "a kinematic body's zero inverse gives none");

        // In the rover frame: the angular momentum of a spin is the same vector whichever axes it is reckoned in.
        Quaternion frame = Quaternion.Normalize(new Quaternion(0.3f, -0.5f, 0.2f, 0.8f));
        Matrix4x4 rover = HandOver.ToRoverAxes(inertia, frame);
        Vector3 spinRover = new(0.4f, -1.1f, 0.7f);
        Vector3 spinVehicle = Vector3.Transform(spinRover, frame);
        Vector3 momentumVehicle = Vector3.Transform(spinVehicle, inertia);
        Vector3 momentumRover = Vector3.Transform(spinRover, rover);
        Check.Near("angular momentum, rover vs vehicle axes", Vector3.Distance(Vector3.Transform(momentumRover, frame), momentumVehicle), 0, 1e-3);
    }

    private static void Accelerations_as_the_game()
    {
        Quaternion body = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        Matrix4x4 inverse = HandOver.Symmetric(1 / 10f, 0, 1 / 20f, 0, 0, 1 / 40f);
        HandOver.Accelerations(new Vector3(100, 0, 0), new Vector3(0, 0, 40), new Vector3(0, -1.62f, 0), 1 / 50f, inverse, body,
            out Vector3 linear, out Vector3 angular);
        // 100 N along the body's X is along the physics Y after the turn: 2 m/s2, plus the field's -1.62.
        Check.Near("linear X", linear.X, 0, 1e-5);
        Check.Near("linear Y", linear.Y, 2 - 1.62, 1e-5);
        Check.Near("angular about Z", angular.Z, 1, 1e-5);
    }

    private static void Angular_impulse_moves_to_centre()
    {
        // A push of 1 N s along X at a piece 2 m above the body's centre: about the centre it turns the body about -Z.
        Vector3 about = HandOver.AboutCentre(Vector3.Zero, new Vector3(0, 2, 0), Vector3.Zero, new Vector3(1, 0, 0));
        Check.Near("angular impulse about Z", about.Z, -2, 1e-6);
        Check.Near("nothing else", about.X * about.X + about.Y * about.Y, 0, 1e-12);
    }

    private static void Hit_energy()
    {
        // A 400 kg rover at 3 m/s into a boulder ahead (+Z): the impulse on the boulder points +Z.
        Check.True(HandOver.HitEnergy(new Vector3(0, 0, 500), new Vector3(0, -0.3f, 1), new Vector3(0, 0, 3), Vector3.Zero, 400,
            out float energy, out Vector3 separation), "a rover driving into a boulder hits it");
        Check.Near("energy (J)", energy, 0.5 * 400 * 9, 1e-2);
        Check.Near("separation velocity along the push", separation.Z, 3, 1e-5);
        Check.True(!HandOver.HitEnergy(new Vector3(0, 0, 500), Vector3.Zero, new Vector3(0, 0, -1), Vector3.Zero, 400, out _, out _),
            "moving away is no hit");
        Check.True(!HandOver.HitEnergy(Vector3.Zero, Vector3.Zero, new Vector3(0, 0, 3), Vector3.Zero, 400, out _, out _), "no push, no hit");
    }

    private static void Drive_legs()
    {
        var go = new DriveCommand(1, 0, 0, 0, 0, 0, 0, 1, DriveAids.All);
        var stop = new DriveCommand(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All);
        var script = new DriveScript([new DriveLeg(go, 100, 50), new DriveLeg(stop, 6, 0)]);
        Check.True(script.Advance(0, 0) == go, "starts with the first leg");
        Check.True(script.Advance(10, 49.9) == go, "drives on short of 50 m");
        Check.True(script.Advance(11, 50) == stop, "50 m ends the first leg");
        Check.True(script.Advance(16.9, 51) == stop, "brakes for 6 s");
        Check.True(script.Advance(17.1, 51) == null && script.Done, "then done");
        var timed = new DriveScript([new DriveLeg(go, 2, 1000)]);
        timed.Advance(0, 0);
        Check.True(timed.Advance(2, 5) == null, "time ends a leg that has not gone its distance");
    }

    private static void Turn_back_drops_next_map()
    {
        var body = new Flat();
        var ground = new GroundMaps(0.5f, reanchorDistance: 100);
        var patch = new GroundPatch();
        var hubs = new Vec3d[2];
        float[] pads = [0.25f, 0.25f];
        void At(double east)
        {
            double angle = east / Moon;
            Vec3d up = new(Math.Cos(angle), Math.Sin(angle), 0), along = new(-Math.Sin(angle), Math.Cos(angle), 0);
            Vec3d rover = up * (Moon + 0.5);
            hubs[0] = rover;
            hubs[1] = rover + along * 0.1;
            ground.Step(patch, hubs, pads, 0.3f, rover, along * 6, 0.5, Quaternion.Identity, body);
        }
        At(0);
        At(101);
        Check.True(ground.Preparing, "past the re-anchor distance the next map is made");
        At(99);
        Check.True(!ground.Preparing, "back inside it, that map is dropped");
        Check.InRange("map moves", ground.Switches, 0, 0);
    }

    private const double Moon = 1_737_400;

    private sealed class Flat : ITerrainRadius
    {
        public double RadiusAt(Vec3d d) => Moon;
    }
}
