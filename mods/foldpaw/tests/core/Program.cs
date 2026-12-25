using Brutal.Numerics;
using Foldpaw;

static void Check(bool condition, string test)
{
    if (!condition) throw new InvalidOperationException(test);
}

static void Near(double3 actual, double3 expected, string test) =>
    Check((actual - expected).Length() < 1e-8, $"{test}: expected {expected}, got {actual}");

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

foreach (double3 miss in new[] { a.Right * (Gate.HalfWidth + 0.001), a.Up * (Gate.HalfHeight + 0.001) })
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
Near(ceiling.Center, origin - double3.UnitZ * .90, "ceiling clearance");
Near(ceiling.Normal, double3.UnitX, "ceiling faces shooter");
var deck = Gate.OnFace(origin, double3.UnitZ, double3.UnitZ, double3.UnitZ)!.Value;
Near(deck.Center, origin + double3.UnitZ * .90, "directly underneath");
Near(deck.Visual(3).Center, deck.Center + double3.UnitZ * 1.70, "scaled deck keeps its sill");
Near(ceiling.Visual(2).Center, ceiling.Center - double3.UnitZ * .85, "scaled ceiling keeps its top");
Near(wall.Visual(.5).Center, wall.Center, "wall keeps its center");
Near(deck.Center, origin + double3.UnitZ * .90, "resizing never moves physical plane");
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
Check(sweep.Step(a.Center - a.Normal, [new(a, b, EnterPink: false, EnterYellow: false)], out _, out _, out _) == 0,
    "other planets cannot trigger a local crossing");

var random = new Random(6121);
for (int i = 0; i < 1000; i++)
{
    doubleQuat turn = doubleQuat.CreateFromYawPitchRoll(random.NextDouble() * 6,
        random.NextDouble() * 6, random.NextDouble() * 6);
    var tilted = new Gate(b.Center, double3.Transform(b.Normal, turn), double3.Transform(b.Up, turn));
    var face = Gate.OnFace(origin, tilted.Normal, a.Up, a.Normal)!.Value;
    Near(face.Up, a.Up, "vertical relative to suit");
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
