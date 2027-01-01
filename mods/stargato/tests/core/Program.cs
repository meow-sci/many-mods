using Brutal.Numerics;
using Stargato;

static void Check(bool condition, string test)
{
    if (!condition) throw new InvalidOperationException(test);
}

static void Near(double3 actual, double3 expected, string test) =>
    Check((actual - expected).Length() < 1e-8, $"{test}: expected {expected}, got {actual}");

Check(TransitPitch.At(0) == .88f && TransitPitch.At(3) == 1f, "walking whoosh");
Check(TransitPitch.At(10) < TransitPitch.At(20) && TransitPitch.At(28) == 2f, "accelerating whoosh");
Check(TransitPitch.At(3000) == 2f && TransitPitch.At(double.NaN) == 1f, "safe pitch limits");

// Compare the plane support calculation with all four trapezoid corners.
// Include a grazing bottom corner which a rectangle at the top width misses.
{
    floatPlane[] planes = [new(1, 0, 0, 0)];
    bool Hidden(double x) => Aperture.Outside(planes, new double3(x, 0, 0), double3.UnitX, double3.UnitY);
    Check(!Hidden(-1.15) && !Hidden(-1.205) && Hidden(-1.22), "wide sill and grazing tolerance");
    planes = [new(1, 0, 0, .5f), new(-1, 0, 0, .5f), new(0, 1, 0, .5f), new(0, -1, 0, .5f)];
    Check(!Hidden(0), "opening surrounds screen");
    var gen = new Random(719);
    for (int i = 0; i < 1000; ++i)
    {
        double angle = gen.NextDouble() * Math.Tau;
        double3 right = new(Math.Cos(angle), Math.Sin(angle), 0);
        double3 up = new(-right.Y, right.X, 0);
        double3 center = new(gen.NextDouble() * 6 - 3, gen.NextDouble() * 6 - 3, 0);
        bool expected = false;
        foreach (var plane in planes)
        {
            double Distance(double3 p) => double3.Dot(double3.Unpack(plane.Normal), p) + plane.D;
            expected |= Distance(center + up + right) < -.01 && Distance(center + up - right) < -.01 &&
                Distance(center - up + 1.2 * right) < -.01 && Distance(center - up - 1.2 * right) < -.01;
        }
        Check(Aperture.Outside(planes, center, right, up) == expected, "rotated aperture plane test");
    }
    var motion = new FeedMotion();
    bool Still(double x = 0, float fov = 1) =>
        motion.Update(new double3(x, 0, 0), double3.UnitZ, double3.UnitY, fov, 1.5f);
    for (int i = 0; i < 9; ++i) Check(!Still(), "wait for steady view");
    Check(Still(.0002) && !Still(.002), "ignore idle jitter and refresh on movement");
    for (int i = 0; i < 12; ++i) Still();
    Check(Still() && !Still(fov: .95f), "zoom refresh");
    Console.WriteLine("Portal visibility and stationary view checks passed.");
}

var origin = new double3(0, 0, 6_371_000);
var a = new Gate(origin, double3.UnitX, double3.UnitZ);
var b = new Gate(origin + new double3(25, -10, 1), double3.UnitY, double3.UnitZ);
var sweep = new Crossing();
int Step(double3 point) => sweep.Step(point, a, b, out _);

var walking = a.Center + new double3(0, 0.2, -0.35);
Check(Step(walking + a.Normal * 0.01) == 0, "arm on first sample");
Check(sweep.Step(walking, a, b, out var exit) == 1, "walk onto plane");
Near(exit, b.Center + new double3(0.2, 0.04, -0.35), "walking exit and clearance");
Check(Step(exit) == 0 && Step(exit + b.Normal) == 0, "no rebound or phantom crossing");
Check(sweep.Step(exit - b.Normal * 0.24, a, b, out var back) == 2, "return through second gate");
Near(back, walking + a.Normal * 0.20, "return offset and overshoot");

sweep.Reset();
Check(Step(origin + new double3(5, 2, -0.3)) == 0, "arm jump");
Check(sweep.Step(origin + new double3(-5, -2, 0.9), a, b, out var jumped) == 1,
    "fast jump with both endpoints outside the opening");
Near(jumped, b.Center + new double3(-2, 5, 0.9), "remaining travel");
Near(a.MapDirection(new double3(-10, -4, 1.2), b), new double3(-4, 10, 1.2), "vertical velocity");

foreach (double3 miss in new[] { a.Right * (Gate.HalfWidth * 1.1 + 0.001), a.Up * (Gate.HalfHeight + 0.001) })
{
    sweep.Reset();
    Check(Step(origin + miss + a.Normal) == 0 && Step(origin + miss - a.Normal) == 0, "outside rim");
}
sweep.Reset();
Check(Step(origin - a.Normal) == 0 && Step(origin + a.Normal) == 0, "back to front");
sweep.Reset();
Check(Step(origin - a.Normal) == 0, "reset clears history");
var earlier = a with { Center = origin + a.Normal * 2 };
sweep.Reset();
sweep.Step(origin + a.Normal * 5, a, earlier, out _);
Check(sweep.Step(origin - a.Normal, a, earlier, out _) == 2, "earliest plane wins");

var wall = Gate.OnFace(origin, double3.UnitX, double3.UnitZ, double3.UnitX)!.Value;
Near(wall.Center, origin + double3.UnitX * .05, "wall offset");
Near(wall.Normal, double3.UnitX, "wall normal");
var ceiling = Gate.OnFace(origin, -double3.UnitZ, double3.UnitZ, double3.UnitX)!.Value;
Near(ceiling.Center, origin - double3.UnitZ * .05, "ceiling clearance");
Near(ceiling.Normal, -double3.UnitZ, "ceiling faces down");
var deck = Gate.OnFace(origin, double3.UnitZ, double3.UnitZ, double3.UnitX)!.Value;
Near(deck.Center, origin + double3.UnitZ * .05, "floor clearance");
Near(deck.Normal, double3.UnitZ, "floor faces up");
var stood = deck.Rotate(90, true);
Near(stood.Bottom, deck.Bottom, "bottom hinge");
Near(stood.Rotate(-90, true).Transit.Center, deck.Transit.Center, "restore deck clearance");
Near(stood.Normal, double3.UnitX, "upright faces shooter");
Near(stood.Up, double3.UnitZ, "upright vertical");
Near(deck.Translate(2, .35).Transit.Center, deck.Transit.Center, "partial floor clearance");
var lifted = deck.Translate(2, 1);
Near(lifted.Transit.Center, lifted.Center, "free-space transfer plane");
Near(stood.Turn(0, 90).Up, stood.Normal, "red ring");
Near(stood.Turn(1, 90).Normal, stood.Right, "green ring");
Near(stood.Turn(2, 90).Up, -stood.Right, "blue ring");
for (int i = 0; i < 3; i++)
{
    var rotated = stood.Turn(i, 37);
    Near(rotated.Center, stood.Center, "fixed ring centre");
    Near(rotated.Axis(i), stood.Axis(i), "local axis invariant");
    Near(rotated.Turn(i, -37).Normal, stood.Normal, "reversible rotation");
}
Near(stood.OffsetsFrom(stood), double3.Zero, "fresh translation");
Near(stood.AnglesFrom(stood), double3.Zero, "fresh rotation");
var compound = stood.Turn(0, 25).Turn(1, -61).Turn(2, 47);
Near(compound.AnglesFrom(stood), new double3(25, -61, 47), "XYZ rotation readout");
Near(compound.Translate(2, .75).Translate(0, -.4).OffsetsFrom(compound),
    new double3(-.4, 0, .75), "translation follows visible axes");
foreach (var angle in new[] { -167f, -90f, 90f, 138f })
    Near(stood.Turn(1, angle).AnglesFrom(stood), new double3(0, angle, 0), "Y ring past vertical");
Near(stood.Resize(5).Bottom, deck.Bottom, "resize at sill");
Near(deck.Resize(5).Center, deck.Center, "resize flush at hit");
Near(stood.Rotate(90, false).Up, stood.Up, "tilt axis");
Near(stood.Rotate(90, false).Normal, stood.Right, "tilt normal");
Check(Gate.Snap(85) == 90 && Gate.Snap(-94) == -90 && Gate.Snap(78) == 78 && Gate.Snap(4) == 0, "quarter-turn stops");
Near(a.Bottom, origin - a.Up * 1.0625, "default height");
Check(a.Contains(a.Right * .85 - a.Up) && !a.Contains(a.Right * .75 + a.Up), "trapezoid taper");
Check(a.Contains(a.Right * .78) && !a.Contains(a.Right * .8), "new default waist");
Check(a.Resize(5).Contains(a.Right * 3) && !a.Resize(.5f).Contains(a.Right * .40), "scaled crossing bounds");
sweep.Reset();
sweep.Step(origin + double3.UnitZ * 2, deck, b, out _);
Check(sweep.Step(origin + double3.UnitZ * .65, deck, b, out _) == 1, "fall through before contact");
sweep.Reset();
var large = a.Resize(4);
var small = b.Resize(.5f);
sweep.Step(origin + a.Right * 2 + a.Normal, large, small, out _);
Check(sweep.Step(origin + a.Right * 2 - a.Normal, large, small, out var scaled) == 1, "large entrance");
Near(scaled, b.Center - b.Right * .25 + b.Normal, "exit coordinates scale but overshoot does not");
Check(Gate.OnFace(origin, double3.Zero, double3.UnitZ, double3.UnitX) == null, "invalid face");
sweep.Reset();
var distant = b with { Center = origin + double3.UnitY * 120000 };
Link[] links = [new(a, b), new(wall, distant)];
sweep.Step(origin + double3.UnitX * 2, links, out _, out _, out _);
Check(sweep.Step(origin - double3.UnitX, links, out var far, out var source, out var dest) == 1 &&
    source == wall.Transit && dest == distant, "earliest of two owners, before wall contact");
Near(far, distant.Center + double3.UnitY * 1.55, "long-range overshoot");
Check(sweep.Step(far, links, out _, out _, out _) == 0, "never sweep a long teleport");
Check(sweep.Step(distant.Center, links, out var arrival, out _, out _) == 2, "return to wall");
Near(arrival, origin + double3.UnitX * .59, "emerge outside solid wall");

// A stationary passenger must never cross as the whole drum sweeps past
// the old position. Then take a real step across that same moving plane.
var ship = a.Transform(new double3(-7000, 320, 19), doubleQuat.CreateFromYawPitchRoll(.23, -.1, .06));
sweep.Reset();
sweep.Step(a.Center + a.Normal, a, b, out _);
Check(sweep.Step(ship.Center + ship.Normal, [new(ship, b, a)], out _, out _, out _) == 0, "ride the drum");
var moved = ship with { Center = ship.Center + double3.UnitX * 7000 };
Check(sweep.Step(moved.Center - moved.Normal * .2, [new(moved, b, ship)], out var through, out _, out _) == 1,
    "cross the rotating deck");
Near(through, b.Center + b.Normal * .2, "relative overshoot");
sweep.Reset();
sweep.Step(a.Center + a.Normal, a, b, out _);
Check(sweep.Step(a.Center - a.Normal, [new(a, b, EnterSolid: false, EnterDashed: false)], out _, out _, out _) == 0,
    "other planets cannot trigger a local crossing");

var random = new Random(6121);
for (int i = 0; i < 1000; i++)
{
    doubleQuat turn = doubleQuat.CreateFromYawPitchRoll(random.NextDouble() * 6,
        random.NextDouble() * 6, random.NextDouble() * 6);
    var tilted = new Gate(b.Center, double3.Transform(b.Normal, turn), double3.Transform(b.Up, turn));
    var edited = tilted.Rotate(37, true).Rotate(-64, false).Resize(2.5f);
    var slid = edited.Move(.43, 0).Move(0, -.78);
    Near(slid.Center - edited.Center, edited.Right * .43 - edited.Up * .78, "move on rotated gate axes");
    Check(Math.Abs(edited.Depth(slid.Center)) < 1e-8, "slide stays in plane");
    Check(slid with { Center = edited.Center } == edited, "preserve orientation, size and hinge");
    Near(slid.Transform(origin, turn).Center, edited.Transform(origin, turn).Move(.43, -.78).Center,
        "translation follows rotating host");
    var face = Gate.OnFace(origin, tilted.Normal, a.Up, a.Normal)!.Value;
    Near(face.Normal, tilted.Normal, "parallel to picked surface");
    var perpendicular = face.Resize(2.5f).StandAtHit(a.Normal);
    Near(perpendicular.Bottom, face.Center, "stand on hit point");
    Near(perpendicular.Up, face.Normal, "perpendicular up axis");
    Near(perpendicular.Resize(.5f).Bottom, face.Center, "resize about hit point");
    Check(Math.Abs(double3.Dot(perpendicular.Normal, face.Normal)) < 1e-8 &&
        double3.Dot(perpendicular.Normal, a.Normal) >= -1e-8, "perpendicular faces shooter");
    Near(face.StandAtHit(face.Normal).Normal, -face.Up, "head-on perpendicular fallback");
    Check(Math.Abs(double3.Dot(face.Normal, face.Up)) < 1e-9, "orthogonal frame");
    double nearest = double.PositiveInfinity;
    foreach (int signX in new[] { -1, 1 })
    foreach (int signY in new[] { -1, 1 })
    {
        var corner = face.Center + face.Right * (signX * Gate.HalfWidth) + face.Up * (signY * Gate.HalfHeight);
        nearest = Math.Min(nearest, double3.Dot(corner - origin, tilted.Normal));
    }
    Check(Math.Abs(nearest - .05) < 1e-8, "nearest corner clears the tilted face");
    var aligned = Gate.OnFace(origin, tilted.Normal, tilted.Up, tilted.Normal)!.Value;
    Near(aligned.Up, tilted.Up, "kitten body axis in any attitude");
    var velocity = new double3(random.NextDouble(), random.NextDouble(), random.NextDouble()) * 100;
    var mapped = a.MapDirection(velocity, tilted);
    Near(double3.Transform(velocity, a.RotationTo(tilted)), mapped, "rotation agrees with basis");
    Check(Math.Abs(mapped.Length() - velocity.Length()) < 1e-9, "speed preserved");
    Near(tilted.MapPoint(a.MapPoint(origin + velocity, tilted), a), origin + velocity, "round trip");
    var body = doubleQuat.Concatenate(turn, a.RotationTo(tilted));
    Near(double3.Transform(double3.UnitX, body), a.MapDirection(double3.Transform(double3.UnitX, turn), tilted),
        "body facing follows velocity");
}
Console.WriteLine("Traversal checks passed, including 1,000 frame rotations.");
PoseChecks.Run();
