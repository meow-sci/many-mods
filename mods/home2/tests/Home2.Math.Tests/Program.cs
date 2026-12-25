using System;
using System.Collections.Generic;
using System.IO;
using MeowSci.Home2.Core;

namespace Home2.Tests;

/// <summary>Checks of the rest test, the drum frame, the wall distance and the orbits.</summary>
internal static class Program
{
    private const double Deg = Math.PI / 180.0;
    internal static readonly DrumDims Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json")));
    private static readonly double Omega = DrumDims.RpmToOmega(Dims.NominalRpm);

    private static readonly (string Name, Action Run)[] Checks =
    [
        ("cylindrical coordinates round-trip, angle from +Y towards +Z", RoundTrip),
        ("the wall moves with omega x r", WallVelocity),
        ("spin gravity at the floor is 9.826 at 2 rpm", SpinGravity),
        ("an anchor's up points at the axis and its axes are right-handed", Anchors),
        ("the floor radius is the apothem mid facet, more at its edge", FloorFacets),
        ("a body released at half radius meets the floor after 8.27 s", FreeFall),
        ("rest energy: riding the wall 0, standing still the rim speed, sliding the slide", RestEnergy),
        ("rest energy counts a spin against the drum", RestEnergySpin),
        ("rest energy leaves out what one solver step of spin gravity puts into a held body, and no more", RestEnergyStep),
        ("awake, resting, parked after the rest time", ParksAfterRest),
        ("movement starts the timer again", MovementRestarts),
        ("no parking while the drum is off rails, parked bodies let go", DrumOffRails),
        ("every block keeps or makes a body awake", Blocks),
        ("a moving body wakes a parked one within the margin or a second's way, a resting one does not", Threats),
        ("NaN energy and time running backwards never park", BadInput),
        ("wall distance on the axis, at the floor, lip, spokes, hub, outside and in the mouth", Distances),
        ("wall distance is never more than the distance to the colliders", AgainstColliders),
        ("free-flight time follows the stock formula", FreeFlight),
        ("a standing body's up axis points at the axis whichever axis it is", Stands),
        ("the floor reaches from the spokes to the lip and as high as a kitten", AtFloor),
        ("a flying kitten's view keeps the floor's up to near the axis and loses it evenly", ViewShares),
        ("the servo's aim is ahead by what makes it turn at the drum's rate", ServoAims),
        ("a direction carried for a while turns with the drum", Carries),
        ("the editor's room is the game's for a small craft and holds a large one, its camera and its lamps", EditorRooms),
        ("the shipped spawn list has the planned places and reads its fields", Spawns),
        ("a spawn list with a mistake says which", BadSpawns),
        ("the safe altitude keeps a wall rider's orbit out of the air", SafeAltitude),
        .. ToyChecks.All,
        .. SledChecks.All, .. SledPlanChecks.All, .. ElevatorChecks.All, .. DiscoChecks.All, .. DayChecks.All, .. TurnChecks.All,
        .. BalanceChecks.All, .. AxisChecks.All,
        .. CameraChecks.All,
        .. SpotlightChecks.All, .. FloorLightChecks.All,
        ("a spin change comes at once or evenly over its time, and ends on the target", SpinPlans),
        ("a rate the game rounded in a save is told from any other, and the one meant comes back", SavedRates),
    ];

    private static int Main()
    {
        int failed = 0;
        foreach (var (name, run) in Checks)
        {
            try
            {
                run();
                Console.WriteLine($"ok   {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }
        Console.WriteLine($"{Checks.Length - failed}/{Checks.Length} passed");
        return failed == 0 ? 0 : 1;
    }

    // ---- drum frame ---------------------------------------------------------------------------------

    private static void EditorRooms()
    {
        foreach (double reach in (double[])[0.0, 2.0, 100.0, double.NaN, double.PositiveInfinity])
            True(EditorSpace.For(reach).IsGame);
        foreach (double reach in (double[])[101.0, 476.0])
        {
            EditorSpace room = EditorSpace.For(reach);
            True(room.OrbitM + room.PanM < room.RoomM);
            True(EditorSpace.StandOff * reach < room.OrbitM);
            True(room.WallLampM > reach && room.LampM > reach);
            double wall = room.RoomM - room.WallLampM;
            True(1.0 / (wall * wall) > EditorSpace.DarkBelow);
        }
    }

    private static void RoundTrip()
    {
        Near(DrumFrame.FromCylindrical(new Cylindrical(5, 2, 90 * Deg)), new Vec3(5, 0, 2));
        foreach (Vec3 p in new[] { new Vec3(1, 2, 3), new Vec3(-140, 224, 0), new Vec3(7, -3, -4), new Vec3(2, 0, 0) })
            Near(DrumFrame.FromCylindrical(DrumFrame.ToCylindrical(p)), p);
    }

    private static void WallVelocity()
    {
        // Spinning about +X, the point on +Y moves towards +Z.
        Near(DrumFrame.WallVelocity(new Vec3(Omega, 0, 0), new Vec3(30, 224, 0)), new Vec3(0, 0, Omega * 224));
        Near(DrumFrame.WallVelocity(new Vec3(Omega, 0, 0), new Vec3(30, 0, 0)), Vec3.Zero);
    }

    private static void SpinGravity() => Near(DrumFrame.SpinGravity(Omega, 224), 9.826, 0.001);

    private static void Anchors()
    {
        for (double angle = 0; angle < 360; angle += 15)
        {
            AnchorPose pose = DrumFrame.Anchor(-110, 200, angle * Deg);
            Near(pose.Position + 200 * pose.Up, new Vec3(-110, 0, 0));
            Near(Vec3.Dot(pose.Up, pose.Axial), 0);
            Near(Vec3.Cross(pose.Up, pose.Axial), -Vec3.Cross(pose.Axial, pose.Up));
            Near(pose.Spinward, (1 / (Omega * 200)) * DrumFrame.WallVelocity(new Vec3(Omega, 0, 0), pose.Position));
        }
    }

    private static void FloorFacets()
    {
        double half = 180.0 / Dims.FloorFacets;
        Near(DrumFrame.FloorRadiusAt(Dims, 0), 224);
        Near(DrumFrame.FloorRadiusAt(Dims, 2 * half * Deg), 224);
        Near(DrumFrame.FloorRadiusAt(Dims, half * Deg), 224 / Math.Cos(half * Deg));
        Near(DrumFrame.FloorRadiusAt(Dims, -179 * 2 * half * Deg), 224);
    }

    private static void FreeFall() => Near(DrumFrame.FreeFallTime(224, Omega, 112), 8.27, 0.005);

    // ---- rest test ----------------------------------------------------------------------------------

    private static void RestEnergy()
    {
        var omega = new Vec3(Omega, 0, 0);
        var at = new Vec3(20, 0, 223);
        Vec3 wall = DrumFrame.WallVelocity(omega, at);
        Near(RestTest.Energy(at, wall, omega, omega), 0);
        Near(RestTest.Energy(at, Vec3.Zero, omega, omega), Math.Pow(Omega * 223, 2), 1e-6);
        Near(RestTest.Energy(at, wall + new Vec3(0.3, 0, 0), omega, omega), 0.09);
    }

    private static void RestEnergyStep()
    {
        var at = new Vec3(10, 223.6, 0);
        var omega = new Vec3(Omega, 0, 0);
        Vec3 wall = DrumFrame.WallVelocity(omega, at);
        double step = Omega * Omega * 223.6 / 60;
        // Measured on a probe core that does not move: up to 0.087 m/s outwards.
        Near(RestTest.Energy(at, wall + new Vec3(0, 0.087, 0), omega, omega), 0);
        Near(RestTest.Energy(at, wall + new Vec3(0, -0.087, 0), omega, omega), 0);
        Near(RestTest.Energy(at, wall + new Vec3(0, step + 0.2, 0), omega, omega), 0.04);
        // Sliding along the wall counts in full.
        Near(RestTest.Energy(at, wall + new Vec3(0, 0.087, 0.087), omega, omega), 0.087 * 0.087);
        Near(RestTest.Energy(at, wall + new Vec3(0.087, 0, 0), omega, omega), 0.087 * 0.087);
        // A body let go of at the wall is past it long before it could park.
        double fallen = Omega * Omega * 223.6 * 0.1;
        True(RestTest.Energy(at, wall + new Vec3(0, fallen, 0), omega, omega) > RestSettings.Default.RestEnergy);
    }

    private static void RestEnergySpin()
    {
        var omega = new Vec3(Omega, 0, 0);
        Near(RestTest.Energy(Vec3.Zero, Vec3.Zero, omega, Vec3.Zero), Omega * Omega);
        // A body still in the inertial frame on the axis is not at rest in the drum: 0.2094^2 is over the threshold.
        True(RestTest.Energy(Vec3.Zero, Vec3.Zero, omega, Vec3.Zero) > RestSettings.Default.RestEnergy);
    }

    private static RestState Run(RestState state, double from, double to, double energy, bool rails = true,
        ParkReason block = ParkReason.None)
    {
        for (double t = from; t <= to + 1e-9; t += 0.1)
            state = RestTest.Advance(state, new RestFacts(t, energy, rails, block), RestSettings.Default);
        return state;
    }

    private static void ParksAfterRest()
    {
        Equal(Run(RestState.Awake, 0, 0, 0.001).Phase, ParkPhase.Resting);
        Equal(Run(RestState.Awake, 0, 0.9, 0.001).Phase, ParkPhase.Resting);
        RestState parked = Run(RestState.Awake, 0, 1.1, 0.001);
        Equal(parked.Phase, ParkPhase.Parked);
        // A parked body is not measured again: it is carried.
        Equal(Run(parked, 2, 3, 50).Phase, ParkPhase.Parked);
        // One long step is enough when the body was already resting at its start.
        RestState once = RestTest.Advance(Run(RestState.Awake, 0, 0, 0.001), new RestFacts(20, 0.001, true, ParkReason.None), RestSettings.Default);
        Equal(once.Phase, ParkPhase.Parked);
    }

    private static void MovementRestarts()
    {
        RestState state = Run(RestState.Awake, 0, 0.8, 0.001);
        state = Run(state, 0.9, 0.9, 0.006);
        Equal(state.Phase, ParkPhase.Awake);
        Equal(state.Reason, ParkReason.Moving);
        Equal(Run(state, 1.0, 1.9, 0.001).Phase, ParkPhase.Resting);
        Equal(Run(state, 1.0, 2.1, 0.001).Phase, ParkPhase.Parked);
    }

    private static void DrumOffRails()
    {
        Equal(Run(RestState.Awake, 0, 5, 0.001, rails: false).Phase, ParkPhase.Resting);
        RestState let = Run(new RestState(ParkPhase.Parked, 0, ParkReason.None), 6, 6, 0, rails: false);
        Equal(let.Phase, ParkPhase.Awake);
        Equal(let.Reason, ParkReason.DrumActive);
    }

    private static void Blocks()
    {
        foreach (ParkReason reason in Enum.GetValues<ParkReason>())
        {
            if (reason == ParkReason.None) continue;
            foreach (ParkPhase phase in Enum.GetValues<ParkPhase>())
            {
                RestState after = Run(new RestState(phase, 0, ParkReason.None), 9, 9, 0, block: reason);
                Equal(after.Phase, ParkPhase.Awake);
                Equal(after.Reason, reason);
            }
        }
    }

    private static void Threats()
    {
        RestSettings set = RestSettings.Default;
        True(RestTest.Threatens(1.9, 0.01, 0.1, set));
        True(!RestTest.Threatens(2.1, 0.01, 0.1, set));
        True(RestTest.Threatens(4.9, 25, 5, set));
        True(!RestTest.Threatens(5.1, 25, 5, set));
        True(RestTest.Threatens(-0.3, 0.01, 0.1, set));
        True(!RestTest.Threatens(-0.3, 0.004, 0.06, set));
        True(RestTest.Threatens(1, double.NaN, double.NaN, set));
        // A rover (up +X, nose +Z) turned about its up axis: with the spin, at the open end, against the spin.
        AnchorPose stood = DrumFrame.Anchor(0, 223, 0.7);
        foreach (var (heading, nose) in new[] { (0.0, stood.Spinward), (90.0, stood.Axial), (180.0, -stood.Spinward) })
            True((DrumFrame.Stand(DrumFrame.Turned(stood, heading), new Vec3(1, 0, 0)).Z - nose).Length < 1e-12);
        // Taken off rails: only a parked body has something to be let go from.
        True(RestTest.WakeAsked(ParkPhase.Parked));
        True(!RestTest.WakeAsked(ParkPhase.Resting) && !RestTest.WakeAsked(ParkPhase.Awake) && !RestTest.WakeAsked(null));
    }

    private static void BadInput()
    {
        Equal(Run(RestState.Awake, 0, 5, double.NaN).Phase, ParkPhase.Awake);
        RestState late = new(ParkPhase.Resting, 1000, ParkReason.None);
        RestState early = RestTest.Advance(late, new RestFacts(3, 0, true, ParkReason.None), RestSettings.Default);
        Equal(early.Phase, ParkPhase.Resting);
        Near(early.Since, 3);
    }

    // ---- wall distance ------------------------------------------------------------------------------

    /// <summary>The drum's end, the spokes' inner face, and where the weights on their cables begin.</summary>
    private static readonly double End = Dims.LengthM / 2, Spokes = Dims.SpokeInnerX, Weights = 319;

    /// <summary>Radius of the tubes' roofs.</summary>
    private static readonly double Tubes = Dims.FloorRadiusM - Dims.Counterweights.Cover.RoofHeightM;

    private static void Distances()
    {
        double spine = Dims.SpineReachM;
        Near(WallDistance.FromSphere(Dims, new Vec3(0, 40, 0), 1), 39 - spine);
        Near(WallDistance.FromSphere(Dims, new Vec3(0, 220, 0), 1), Tubes - 221);
        Near(WallDistance.FromSphere(Dims, new Vec3(0, 0, -223.5), 1), -1);
        foreach (int side in new[] { -1, 1 })
        {
            Near(WallDistance.FromSphere(Dims, new Vec3(side * (Weights - 9), 100, 0), 0), 9);
            Near(WallDistance.FromSphere(Dims, new Vec3(side * 347.5, 222, 0), 0), 0.5);
            Near(WallDistance.FromSphere(Dims, new Vec3(side * (End + 41), 0, 0), 0), End + 41 - Dims.SpokeOuterX - 1);
        }
        True(WallDistance.FromSphere(Dims, new Vec3(0, 300, 0), 0) is > 71.9 and < 72.0);
    }

    /// <summary>The colliders of tools/gen_drum.py as oriented boxes (the hub, a cylinder, apart).</summary>
    private static List<(Vec3 Centre, Vec3 Half, double Turn)> Boxes()
    {
        var boxes = new List<(Vec3, Vec3, double)>();
        void Add(double x, double r, double turn, double lx, double ly, double lz)
            => boxes.Add((new Vec3(x, r * Math.Cos(turn), r * Math.Sin(turn)), new Vec3(lx / 2, ly / 2, lz / 2), turn));
        for (int i = 0; i < Dims.FloorFacets; i++)
            Add(0, Dims.FloorRadiusM + Dims.ShellThicknessM / 2, 2 * Math.PI * i / Dims.FloorFacets, Dims.LengthM, Dims.ShellThicknessM, 10);
        for (int i = 0; i < Dims.LipFacets; i++)
            foreach (int side in new[] { -1, 1 }) Add(side * (End - 1), 222.5, 2 * Math.PI * i / Dims.LipFacets, 2, 3, 29.5);
        for (int i = 0; i < Dims.SpokeCount; i++)
            foreach (int side in new[] { -1, 1 }) Add(side * 339, 124.5, Dims.SpokePhaseDeg * Deg + 2 * Math.PI * i / Dims.SpokeCount, 12, 199, 12);
        WeightSystem w = Dims.Counterweights;
        foreach (WeightRod rod in w.Rods)
        {
            if (rod.IsAlongAxis)
            {
                // The roof; its ramps lie below it.
                Add((w.Cover.MinX + w.Cover.MaxX) / 2, 223.5, rod.AngleDeg * Deg, w.Cover.MaxX - w.Cover.MinX, 1, 2 * w.Cover.RoofHalfWidthM);
                continue;
            }
            Add(rod.X, (6 + 224) / 2.0, rod.AngleDeg * Deg, 2 * w.CableRadiusM, 218, 2 * w.CableRadiusM);
        }
        return boxes;
    }

    private static void AgainstColliders()
    {
        var boxes = Boxes();
        var random = new Random(7);
        for (int n = 0; n < 20000; n++)
        {
            // Half of them close to the shell, where the flat boxes and the round profile differ most.
            double r = n % 2 == 0 ? 215 + random.NextDouble() * 20 : random.NextDouble() * 300;
            double angle = random.NextDouble() * 2 * Math.PI;
            var p = new Vec3((random.NextDouble() - 0.5) * (Dims.LengthM + 120), r * Math.Cos(angle), r * Math.Sin(angle));
            double nearest = Math.Min(new ProfileRect(-Spokes, Spokes, 0, Dims.SpineRadiusM).Distance(p.X, r),
                new ProfileRect(Spokes, Dims.SpokeOuterX, 0, Dims.HubRadiusM).Distance(Math.Abs(p.X), r));
            foreach (var (centre, half, turn) in boxes)
            {
                Vec3 d = p - centre;
                double y = d.Y * Math.Cos(turn) + d.Z * Math.Sin(turn), z = -d.Y * Math.Sin(turn) + d.Z * Math.Cos(turn);
                double dx = Math.Max(Math.Abs(d.X) - half.X, 0), dy = Math.Max(Math.Abs(y) - half.Y, 0), dz = Math.Max(Math.Abs(z) - half.Z, 0);
                nearest = Math.Min(nearest, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            double claimed = WallDistance.FromSphere(Dims, p, 0);
            if (claimed > nearest + 1e-9) throw new Exception($"{p}: claimed {claimed}, colliders at {nearest}");
        }
    }

    private static void FreeFlight()
    {
        Near(WallDistance.FreeFlightTime(22, 5, 0), 4);
        Near(WallDistance.FreeFlightTime(52, 0, 1), 10);
        True(double.IsPositiveInfinity(WallDistance.FreeFlightTime(50, 0, 0)));
        Near(WallDistance.FreeFlightTime(1, 5, 0), 0);
        True(WallDistance.IsNear(11.9, 1, 0, 1 / 60.0));
        True(!WallDistance.IsNear(12.1, 1, 0, 1 / 60.0));
    }

    // ---- standing -----------------------------------------------------------------------------------

    private static void Stands()
    {
        AnchorPose anchor = DrumFrame.Anchor(3, 224, 40 * Deg);
        foreach (Vec3 up in new[] { new Vec3(1, 0, 0), new Vec3(-1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, -1, 0), new Vec3(0, 0, 1), new Vec3(0, 0, -1) })
        {
            var (x, y, z) = DrumFrame.Stand(anchor, up);
            Near(up.X * x + up.Y * y + up.Z * z, anchor.Up);
            Near(Vec3.Cross(x, y), z);
            Near(x.Length, 1);
            Near(y.Length, 1);
        }
        // A kitten looks along its +X, to the open end; a craft on its tail has +Y there.
        Near(DrumFrame.Stand(anchor, new Vec3(0, 0, -1)).X, new Vec3(1, 0, 0));
        Near(DrumFrame.Stand(anchor, new Vec3(1, 0, 0)).Y, new Vec3(1, 0, 0));
    }

    private static void AtFloor()
    {
        True(FloorStand.IsAtFloor(Dims, new Vec3(0, 223.4, 0), 0.7));
        True(FloorStand.IsAtFloor(Dims, new Vec3(Spokes + 1, 0, 223.1), 0.7));
        True(!FloorStand.IsAtFloor(Dims, new Vec3(0, 222.9, 0), 0.7));
        True(!FloorStand.IsAtFloor(Dims, new Vec3(0, 226, 0), 0.7));
        True(!FloorStand.IsAtFloor(Dims, new Vec3(End - 1, 223.4, 0), 0.7));
        True(!FloorStand.IsAtFloor(Dims, new Vec3(-End + 1, 223.4, 0), 0.7));
        True(!FloorStand.IsAtFloor(Dims, Vec3.Zero, 0.7));
    }

    private static void ViewShares()
    {
        Near(FloorStand.ViewShare(Dims, 223), 1);
        Near(FloorStand.ViewShare(Dims, Dims.FloorRadiusM / 2.0), 1);
        Near(FloorStand.ViewShare(Dims, (25 + Dims.FloorRadiusM / 2.0) / 2.0), 0.5);
        Near(FloorStand.ViewShare(Dims, 25), 0);
        Near(FloorStand.ViewShare(Dims, 0), 0);
    }

    private static void ServoAims()
    {
        var omega = new Vec3(Omega, 0, 0);
        var up = new Vec3(0, -1, 0);
        const double gain = 4.5, deadband = 2 * Deg;
        Vec3 aim = FloorStand.ServoAim(up, omega, gain, deadband);
        Near(aim.Length, 1);
        // The servo asks for (body up x aim), its length the angle, times the gain: with the body upright, the drum's turn.
        Vec3 cross = Vec3.Cross(up, aim);
        double angle = Math.Atan2(cross.Length, Vec3.Dot(up, aim));
        Near(((angle - deadband) * gain / cross.Length) * cross, omega);
        Near(FloorStand.ServoAim(up, Vec3.Zero, gain, deadband), up);
        Near(FloorStand.ServoAim(up, omega, 0, deadband), up);
    }

    private static void Carries()
    {
        var omega = new Vec3(Omega, 0, 0);
        Near(FloorStand.Carry(new Vec3(0, 1, 0), omega, 90 * Deg / Omega), new Vec3(0, 0, 1));
        Near(FloorStand.Carry(new Vec3(1, 0, 0), omega, 5), new Vec3(1, 0, 0));
        Near(FloorStand.Carry(new Vec3(1, 2, 3), Vec3.Zero, 5), new Vec3(1, 2, 3));
    }

    // ---- spawn list ---------------------------------------------------------------------------------

    private static void Spawns()
    {
        SpawnList list = SpawnList.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-spawn.json")), Dims);
        foreach (string id in new[] { "axis-centre", "halfway", "floor-mid", "floor-spokes", "halfway-spokes", "axis-spokes", "floor-open", "axis-open",
                     "outside-open", "outside-hub" }) list.Anchor(id);
        Equal(list.Anchor("floor-mid").Radius, null);
        Equal(list.Anchor("halfway").Radius, 112.0);
        Equal(list.Anchor("floor-spokes").X, -Dims.SpokeInnerX + 18);
        Equal(list.Anchor("outside-open").X, End + 60);
        True(list.Anchor("halfway").Corotate && !list.Anchor("axis-centre").Corotate);
        Equal(list.Item("kitten").Up, new Vec3(0, 0, -1));
        Equal(list.Item("probe").Up, new Vec3(1, 0, 0));
        // Every place is clear of the walls for something of 3 m, or on the deck.
        foreach (SpawnAnchor a in list.Anchors)
            if (a.AheadOfKitten != null) continue;
            else if (a.Id.StartsWith("deck-"))
                True(FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(a.X, a.Radius!.Value, a.AngleDeg * Deg)), out double over, out _) && over is > 0.5 and < 1.5);
            else if (a.Radius is { } radius)
                True(WallDistance.FromSphere(Dims, DrumFrame.FromCylindrical(new Cylindrical(a.X, radius, a.AngleDeg * Deg)), 3) > 2);
            else True(FloorStand.IsAtFloor(Dims, new Vec3(a.X, 223.5, 0), 0.7));
    }

    private static void BadSpawns()
    {
        const string item = """{"id":"k","kind":"kitten"}""", anchor = """{"id":"a","x":0,"radius":0}""";
        SpawnList.Parse($$"""{"anchors":[{{anchor}}],"spawnables":[{{item}}]}""", Dims);
        foreach (string bad in new[]
                 {
                     """{"anchors":[],"spawnables":[]}""",
                     $$"""{"anchors":[{{anchor}},{{anchor}}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{"id":"a","x":0}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{"id":"a","radius":0}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{"id":"a","x":0,"fromSpokes":5,"radius":0}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{"id":"a","x":0,"radius":"wall"}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{"id":"a","x":0,"radius":0,"motion":"fast"}],"spawnables":[{{item}}]}""",
                     $$"""{"anchors":[{{anchor}}],"spawnables":[{"id":"p","kind":"part"}]}""",
                     $$"""{"anchors":[{{anchor}}],"spawnables":[{"id":"p","kind":"part","part":"x","up":"X"}]}""",
                     $$"""{"anchors":[{{anchor}}],"spawnables":[{"id":"p","kind":"part","prat":"x"}]}""",
                 })
        {
            try { SpawnList.Parse(bad, Dims); }
            catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException) { continue; }
            throw new Exception($"accepted {bad}");
        }
    }

    // ---- orbits -------------------------------------------------------------------------------------

    private static void SafeAltitude()
    {
        const double mu = 3.986e14, radius = 6.371e6, air = 100e3;
        double rim = Omega * 224;
        double altitude = Inertia.MinSafeAltitude(mu, radius, air, rim);
        True(altitude is > 300e3 and < 400e3);
        // A body on the wall, slower than the drum by the rim speed: its low point.
        double r = radius + altitude, v = Math.Sqrt(mu / r) - rim;
        double a = 1 / (2 / r - v * v / mu);
        double low = 2 * a - r - radius;
        True(low > air + 45e3);
        Near(Inertia.MaxRimSpeed(mu, radius, air, altitude), rim, 0.01);
        Equal(Inertia.MaxRimSpeed(mu, radius, air, 120e3), 0.0);
        // At the most a drum may turn the height still fits to the metre.
        double most = DrumDims.RpmToOmega(Dims.MaxRpm) * 224;
        Near(Inertia.MaxRimSpeed(mu, radius, air, Inertia.MinSafeAltitude(mu, radius, air, most)), most, 1e-6);
        // Round the Moon nothing is high enough for that: the best there is, and what it allows.
        const double moonMu = 4.905e12, moon = 1.7374e6;
        double peak = Inertia.FastestSafeRim(moonMu, moon, 0);
        True(DrumDims.OmegaToRpm(peak / 224) is > 6 and < 8);
        double best = Inertia.MinSafeAltitude(moonMu, moon, 0, most);
        Near(Inertia.MaxRimSpeed(moonMu, moon, 0, best), peak, 1e-6);
        True(Inertia.MaxRimSpeed(moonMu, moon, 0, best * 1.1) < peak && Inertia.MaxRimSpeed(moonMu, moon, 0, best * 0.9) < peak);
    }

    // ---- spin ---------------------------------------------------------------------------------------

    private static void SpinPlans()
    {
        var now = new SpinPlan(Omega, Omega / 2, 100, 0);
        True(now.IsDoneAt(100));
        Equal(now.RateAt(100), Omega / 2);
        var ramp = new SpinPlan(0.2, 0.1, 100, 50);
        Equal(ramp.RateAt(99), 0.2);
        Near(ramp.RateAt(125), 0.15);
        True(!ramp.IsDoneAt(149.9) && ramp.IsDoneAt(150));
        Equal(ramp.RateAt(150), 0.1);
        Equal(ramp.RateAt(1e9), 0.1);
        Equal(new SpinPlan(0.2, 0.1, 100, double.NaN).RateAt(100), 0.1);
    }

    private static void SavedRates()
    {
        for (int hundredths = -600; hundredths <= 600; hundredths++)
        {
            if (hundredths == 0) continue;
            double meant = DrumDims.RpmToOmega(hundredths / 100.0);
            double saved = double.Parse(Math.Round(meant, 4, MidpointRounding.AwayFromZero).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.CultureInfo.InvariantCulture);
            Near(SavedRate.Restore(saved) ?? throw new Exception($"{hundredths / 100.0} rpm is not told"), meant, 1e-12);
            Equal(SavedRate.Restore(meant), null);
        }
        Equal(SavedRate.Restore(0.0), null);
        // 1.995 rpm: no whole hundredth is saved as this.
        Equal(SavedRate.Restore(0.2089), null);
        Equal(SavedRate.Restore(double.NaN), null);
    }

    // ---- helpers ------------------------------------------------------------------------------------

    internal static void Near(double actual, double expected, double tolerance = 1e-9)
    {
        if (!(Math.Abs(actual - expected) <= tolerance)) throw new Exception($"{actual} is not {expected} +- {tolerance}");
    }

    internal static void Near(Vec3 actual, Vec3 expected)
    {
        if (!((actual - expected).Length <= 1e-9)) throw new Exception($"{actual} is not {expected}");
    }

    internal static void Equal<T>(T actual, T expected)
    {
        if (!Equals(actual, expected)) throw new Exception($"{actual} is not {expected}");
    }

    internal static void True(bool condition)
    {
        if (!condition) throw new Exception("condition does not hold");
    }
}
