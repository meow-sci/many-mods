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

var random = new Random(6121);
for (int i = 0; i < 1000; i++)
{
    doubleQuat turn = doubleQuat.CreateFromYawPitchRoll(random.NextDouble() * 6,
        random.NextDouble() * 6, random.NextDouble() * 6);
    var tilted = new Gate(b.Center, double3.Transform(b.Normal, turn), double3.Transform(b.Up, turn));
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
