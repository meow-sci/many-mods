using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>One ready-made rover as the game would hand it over: its parts, mass, inertia, centre of mass and home body.</summary>
public sealed record Design(string Name, PlacedPart[] Parts, float Mass, Matrix4x4 Inertia, Vector3 CentreOfMass, string Body)
{
    public RoverRig Build(float gravity, List<string> warnings, int core = -1) =>
        RigBuilder.Build(LabParts.Catalogue, Parts, Mass, Inertia, CentreOfMass, gravity, warnings, core);
}

/// <summary>The catalogue as shipped (mods/ooo-rovers/assets/Content/rover-parts.json), so what is tuned is what ships.</summary>
public static class LabParts
{
    private const string PartsFile = "mods/ooo-rovers/assets/Content/rover-parts.json";
    public const string Prefix = "OutOfOptions_Rover_";

    public static readonly PartCatalogue Catalogue = Load();

    private static PartCatalogue Load()
    {
        string? path = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && path is null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, PartsFile))) path = Path.Combine(dir.FullName, PartsFile);
        if (path is null) throw new FileNotFoundException($"{PartsFile} not found above {AppContext.BaseDirectory}");
        var problems = new List<string>();
        using var stream = File.OpenRead(path);
        var catalogue = PartCatalogue.Load([(Path.GetFileName(path), stream)], problems);
        if (problems.Count > 0) throw new InvalidDataException(string.Join("; ", problems));
        return catalogue;
    }
}

/// <summary>
/// The ready-made rovers of docs/rovers/parts.md, laid out as the editor would place them: +X up, +Z forward, parts
/// at their origins, left-hand suspensions, motors and wheels as the editor turns them (180 degrees about X) or as the
/// left part. Stock parts the lab does not know (panels, seats, crew, tanks) are parts with an empty id and a mass;
/// each design's mass is the one parts.md gives, stock parts taking the rest.
/// </summary>
public static class ReadyMade
{
    public const float KittenMass = 100;   // a kitten in its suit with what it carries
    public const float RoverSeatMass = 7;      // OutOfOptions_Rover_Seat (Moon Buggy)
    public const float BucketSeatMass = 14;    // OutOfOptions_Rover_SeatBucket (Dune Runner)

    public static IReadOnlyList<Design> All { get; } =
        [Scout(), Surveyor(), Hauler(), MoonBuggy(), DuneRunner(), TankCrawler(), Plank()];

    public static Design? Find(string name) =>
        All.FirstOrDefault(d => d.Name.Replace(" ", "").Equals(name.Replace(" ", "").Replace("-", ""), StringComparison.OrdinalIgnoreCase));

    /// <summary>Scout: Rover Body S, Core Tiny, Battery S, two rocker-bogies S, six Motor S and Scout wheels, two panels; 90 kg, Mars.</summary>
    public static Design Scout()
    {
        var c = new Craft("Scout", "mars");
        int body = c.Body("ChassisS", -1, default);
        c.Body("CoreS", body, new(0.10f, 0, 0.15f));
        c.Body("BatteryS", body, new(0.10f, 0, -0.15f));
        c.Stock(body, new(0.13f, 0, 0), 4, new(0.02f, 0.9f, 0.6f));    // two small solar panels on the deck
        c.RockerBogies("S", body, 0.23f, 0.15f, "MotorS", "WheelScout");
        return c.Finish(90);
    }

    /// <summary>Surveyor: Rover Body M, Core, Battery M, two rocker-bogies M, six Motor M and Fine-Tread wheels, mast, panels; 430 kg.</summary>
    public static Design Surveyor()
    {
        var c = new Craft("Surveyor", "mars");
        int body = c.Body("ChassisM", -1, default);
        c.Body("CoreM", body, new(0.21f, 0, 0.55f));
        c.Body("BatteryM", body, new(0.21f, 0, -0.45f));
        c.Stock(body, new(0.21f + 0.5f, 0.35f, 0.75f), 8, new(1.05f, 0.15f, 0.15f));  // the mast
        c.Stock(body, new(0.23f, 0, 0), 30, new(0.03f, 1.8f, 1.6f));                  // four solar panels
        c.RockerBogies("M", body, 0.55f, 0.27f, "MotorM", "WheelFineTread");
        return c.Finish(430);
    }

    /// <summary>Hauler: Rover Frame L, Core, Battery L, six Wishbone Corners L, six Motor L and Mesh wheels; 330 kg.</summary>
    public static Design Hauler()
    {
        var c = new Craft("Hauler", "luna");
        int body = c.Body("ChassisL", -1, default);
        c.Body("CoreM", body, new(0.08f, 0, -1.1f));
        c.Body("BatteryL", body, new(-0.068f, 0, 1.17f));
        foreach (float z in new[] { 1.2f, 0, -1.2f }) c.Corners(body, "CornerL", "MotorL", "WheelMesh", 0.5f, 0, z);
        return c.Finish(330);
    }

    /// <summary>Moon Buggy: Rover Frame L, Core, Battery L, two Rover Seats with kittens, four corners L, Motor L, Mesh wheels.</summary>
    public static Design MoonBuggy()
    {
        var c = new Craft("Moon Buggy", "luna");
        int body = c.Body("ChassisL", -1, default);
        c.Body("CoreM", body, new(0.08f, 0, -1.1f));
        c.Body("BatteryL", body, new(-0.068f, 0, 1.17f));
        foreach (float y in new[] { 0.46f, -0.46f })   // on a stock plate across the frame
        {
            c.Stock(body, new(0.2f, y, -0.13f), RoverSeatMass, new(0.5f, 0.45f, 0.45f));
            c.Stock(body, new(0.45f, y, -0.08f), KittenMass, new(0.9f, 0.4f, 0.35f));
        }
        foreach (float z in new[] { 1.15f, -1.15f }) c.Corners(body, "CornerL", "MotorL", "WheelMesh", 0.5f, 0, z);
        return c.Finish(250 + 2 * KittenMass);
    }

    /// <summary>Dune Runner: Dune Frame, Core, two Battery L, two Rover Bucket Seats with kittens, four Long-Travel Corners XL, Motor XL, Spring wheels.</summary>
    public static Design DuneRunner()
    {
        var c = new Craft("Dune Runner", "earth");
        int body = c.Body("ChassisDune", -1, default);
        c.Body("CoreM", body, new(0.175f, 0, 1.2f));
        c.Body("BatteryL", body, new(-0.175f, 0.3f, 0.6f), down: true);    // under the floor
        c.Body("BatteryL", body, new(-0.175f, -0.3f, 0.6f), down: true);
        foreach (float y in new[] { 0.46f, -0.46f })   // on a stock plate across the upper side rails
        {
            c.Stock(body, new(0.36f, y, 0.05f), BucketSeatMass, new(0.5f, 0.45f, 0.45f));
            c.Stock(body, new(0.67f, y, 0.1f), KittenMass, new(0.9f, 0.4f, 0.35f));
        }
        foreach (float z in new[] { 1.3f, -1.3f }) c.Corners(body, "CornerXL", "MotorXL", "WheelSpring", 0.6f, 0, z);
        return c.Finish(570 + 2 * KittenMass);
    }

    /// <summary>
    /// Tank Crawler as assets/Vehicles builds it (tools/make-ready-made.py): a stock 1 m tank lying along the rover
    /// (96.6 kg dry), a stock 1 m strut node cube stacked on each end (0 kg in the game), a Wishbone Corner L low on each side of each cube,
    /// Motor L, Mesh wheels; Core and Battery M on the tank. Nothing else of ours.
    /// </summary>
    public static Design TankCrawler()
    {
        var c = new Craft("Tank Crawler", "luna");
        // The stack axis of a tank lying down points forward: the tank is turned 90 degrees, which the rig never sees.
        int tank = c.Stock(-1, default, 96.6f, new(1f, 1f, 1f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2));
        c.Body("CoreM", tank, new(0.5f, 0, 0.2f));
        c.Body("BatteryM", tank, new(0.5f, 0, -0.25f));
        foreach (float z in new[] { 1.0344f, -1.0344f })
        {
            int strut = c.Stock(tank, new(0, 0, z), 0, new(1f, 1f, 1f));
            foreach (int side in new[] { 1, -1 })
                c.Corner(strut, "CornerL", "MotorL", "WheelMesh", new(-0.25f, side * 0.53f, z), side);
        }
        return c.Finish(c.PartsMass);
    }

    /// <summary>Plank: one stock panel, Core Tiny, Battery S, four Motor S with Scout wheels straight on its edges.</summary>
    public static Design Plank()
    {
        var c = new Craft("Plank", "luna");
        int panel = c.Stock(-1, default, 6, new(0.05f, 0.5f, 1.0f));
        c.Body("CoreS", panel, new(0.025f, 0, 0.3f));
        c.Body("BatteryS", panel, new(0.025f, 0, -0.2f));
        foreach (float z in new[] { 0.4f, -0.4f })
        foreach (int side in new[] { 1, -1 })
            c.Wheel(panel, "MotorS", "WheelScout", new(0, side * 0.25f, z), side, "");
        return c.Finish(c.PartsMass);
    }

    /// <summary>Collects parts with their masses and inertia, as the game sums them for a vehicle.</summary>
    private sealed class Craft(string name, string body)
    {
        private static readonly Quaternion Left = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI);
        private readonly List<PlacedPart> _parts = [];
        private readonly List<(float Mass, Vector3 Centre, Vector3 Box, Quaternion Turn, float Spin, Vector3 Axle)> _masses = [];
        private int _payloadParent = -1;
        private static PartCatalogue Cat => LabParts.Catalogue;

        public float PartsMass => _masses.Sum(m => m.Mass);

        private int Add(string id, int parent, string connector, Vector3 at, Quaternion turn)
        {
            int index = _parts.Count;
            _parts.Add(new PlacedPart(index, parent, connector, id, at, turn));
            return index;
        }

        /// <summary>A chassis, core or battery: its origin is its middle (chassis) or its mounting face.</summary>
        public int Body(string name, int parent, Vector3 at, bool down = false)
        {
            string id = LabParts.Prefix + name;
            Vector3 size = Cat.Size(id);
            Quaternion turn = down ? Left : Quaternion.Identity;
            Vector3 centre = name.StartsWith("Chassis", StringComparison.Ordinal) ? at : at + Vector3.Transform(new Vector3(size.X / 2, 0, 0), turn);
            int k = Add(id, parent, "", at, turn);
            _masses.Add((Cat.Mass(id), centre, size, Quaternion.Identity, 0, default));
            if (_payloadParent < 0) _payloadParent = k;
            return k;
        }

        /// <summary>A part the catalogue does not know (empty id), as a box of the given mass at its middle.</summary>
        public int Stock(int parent, Vector3 at, float mass, Vector3 box, Quaternion? turn = null)
        {
            int k = Add("", parent, "", at, turn ?? Quaternion.Identity);
            _masses.Add((mass, at, box, Quaternion.Identity, 0, default));   // box given in the craft's axes
            if (_payloadParent < 0) _payloadParent = k;
            return k;
        }

        /// <summary>A motor on a hub point facing outboard (<paramref name="side"/> +1 right, -1 left), and its wheel on it.</summary>
        public void Wheel(int parent, string motorName, string wheelName, Vector3 hub, int side, string connector)
        {
            Quaternion turn = side > 0 ? Quaternion.Identity : Left;
            string motorId = LabParts.Prefix + motorName, wheelId = LabParts.Prefix + wheelName;
            float length = Cat.MotorLength(motorId);   // where its Outer connector is
            Vector3 outward = Vector3.Transform(Vector3.UnitY, turn);
            int motor = Add(motorId, parent, connector, hub, turn);
            _masses.Add((Cat.MotorMass(motorId), hub + outward * length / 2, default, Quaternion.Identity, 0, default));
            Vector3 wheelAt = hub + outward * length;
            Add(wheelId, motor, "Outer", wheelAt, turn);
            var spec = Cat.Wheel(wheelId)!;
            _masses.Add((spec.Mass, wheelAt + outward * Cat.WheelCentreY(wheelId), default, Quaternion.Identity, spec.SpinInertia, outward));
        }

        /// <summary>A corner on a body's side at (<paramref name="x"/>, +-<paramref name="sideY"/>, <paramref name="z"/>), both sides.</summary>
        public void Corners(int parent, string corner, string motor, string wheel, float sideY, float x, float z)
        {
            foreach (int side in new[] { 1, -1 }) Corner(parent, corner, motor, wheel, new(x, side * sideY, z), side);
        }

        public void Corner(int parent, string corner, string motor, string wheel, Vector3 at, int side)
        {
            string id = LabParts.Prefix + corner;
            var spec = Cat.Suspension(id)!;
            Quaternion turn = side > 0 ? Quaternion.Identity : Left;
            int k = Add(id, parent, "", at, turn);
            Vector3 P(Vector3 local) => at + Vector3.Transform(local, turn);
            _masses.Add((spec.MassMoving, P(spec.MassCentreMoving), default, Quaternion.Identity, 0, default));
            _masses.Add((Cat.Mass(id) - spec.MassMoving, P(new Vector3(0, 0.3f * spec.Hub.Y, 0)), default, Quaternion.Identity, 0, default));
            Wheel(k, motor, wheel, P(spec.Hub), side, spec.HubConnector);
        }

        /// <summary>
        /// A left and a right rocker-bogie on the body's sides, their pivots placed <paramref name="behind"/> ahead of the
        /// craft's centre of mass as parts.md asks; motors and wheels on all six hubs.
        /// </summary>
        public void RockerBogies(string size, int parent, float sideY, float behind, string motor, string wheel)
        {
            // The centre of mass moves with the rockers: place them twice.
            float z = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                var trial = new Craft(name, body);
                trial._parts.AddRange(_parts);
                trial._masses.AddRange(_masses);
                trial.PlaceRockers(size, parent, sideY, z, motor, wheel);
                z = trial.CentreOfMass().Z + behind;
            }
            PlaceRockers(size, parent, sideY, z, motor, wheel);
        }

        private void PlaceRockers(string size, int parent, float sideY, float z, string motor, string wheel)
        {
            foreach (int side in new[] { 1, -1 })
            {
                string id = LabParts.Prefix + "RockerBogie" + size + (side > 0 ? "Right" : "Left");
                var spec = Cat.Suspension(id)!;
                // The pivot is offset outboard from the mounting face; place the part so the pivot is at z.
                Vector3 at = new(0, side * sideY, z - spec.Pivot.Z);
                int k = Add(id, parent, "", at, Quaternion.Identity);
                _masses.Add((spec.MassRocker, at + spec.MassCentreRocker, default, Quaternion.Identity, 0, default));
                _masses.Add((spec.MassBogie, at + spec.MassCentreBogie, default, Quaternion.Identity, 0, default));
                _masses.Add((Cat.Mass(id) - spec.MassRocker - spec.MassBogie, at + spec.Pivot, default, Quaternion.Identity, 0, default));
                Wheel(k, motor, wheel, at + spec.HubFront, side, "HubFront");
                Wheel(k, motor, wheel, at + spec.HubMiddle, side, "HubMiddle");
                Wheel(k, motor, wheel, at + spec.HubRear, side, "HubRear");
            }
        }

        private Vector3 CentreOfMass()
        {
            float m = 0;
            Vector3 moment = default;
            foreach (var p in _masses)
            {
                m += p.Mass;
                moment += p.Mass * p.Centre;
            }
            return moment / m;
        }

        /// <summary>The craft at <paramref name="mass"/>: what the known parts do not weigh is payload on the first body.</summary>
        public Design Finish(float mass)
        {
            float rest = mass - PartsMass;
            mass = MathF.Max(mass, PartsMass);
            if (rest > 0.01f)
            {
                Vector3 at = _masses[0].Centre + new Vector3(0.1f, 0, 0);
                _parts.Add(new PlacedPart(_parts.Count, _payloadParent, "", "", at, Quaternion.Identity));
                _masses.Add((rest, at, new Vector3(0.2f, 0.4f, 0.4f), Quaternion.Identity, 0, default));
            }
            Vector3 com = CentreOfMass();
            var inertia = new Matrix4x4();
            foreach (var p in _masses)
            {
                Vector3 r = p.Centre - com;
                var box = BoxInertia(p.Mass, p.Box, p.Turn);
                float t = 0.5f * p.Spin, d = p.Spin - t;
                Vector3 a = p.Axle;
                var spin = new Matrix4x4(t + d * a.X * a.X, d * a.X * a.Y, d * a.X * a.Z, 0, d * a.X * a.Y, t + d * a.Y * a.Y, d * a.Y * a.Z, 0,
                    d * a.X * a.Z, d * a.Y * a.Z, t + d * a.Z * a.Z, 0, 0, 0, 0, 0);
                inertia += box + spin + Point(p.Mass, r);
            }
            inertia.M44 = 1;
            return new Design(name, [.. _parts], mass, inertia, com, body);
        }

        private static Matrix4x4 BoxInertia(float m, Vector3 s, Quaternion turn)
        {
            var local = new Matrix4x4(m / 12 * (s.Y * s.Y + s.Z * s.Z), 0, 0, 0, 0, m / 12 * (s.X * s.X + s.Z * s.Z), 0, 0,
                0, 0, m / 12 * (s.X * s.X + s.Y * s.Y), 0, 0, 0, 0, 0);
            var r = Matrix4x4.CreateFromQuaternion(turn);
            var world = Matrix4x4.Transpose(r) * local * r;
            world.M44 = 0;
            return world;
        }

        private static Matrix4x4 Point(float m, Vector3 r) => new(
            m * (r.Y * r.Y + r.Z * r.Z), -m * r.X * r.Y, -m * r.X * r.Z, 0,
            -m * r.X * r.Y, m * (r.X * r.X + r.Z * r.Z), -m * r.Y * r.Z, 0,
            -m * r.X * r.Z, -m * r.Y * r.Z, m * (r.X * r.X + r.Y * r.Y), 0, 0, 0, 0, 0);
    }
}
