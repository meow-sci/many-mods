using MeowSci.MagicLegs.Physics;
using System.Numerics;

static void Check(bool result, string name)
{
    if (!result) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

var settings = new Settings();
Check(settings.Valid && !(settings with { GasExponent = float.NaN }).Valid, "settings bounds");
Check(settings.Force(0, -1, 1) == 0 && settings.Force(0, 0, 1) == 0, "no suction or preload");
Check(settings.Force(.4f, 0, 1) > 2 * settings.Force(.2f, 0, 1), "progressive gas spring");
Check(settings.Force(.2f, -1, 1) < settings.Force(.2f, 0, 1) && settings.Force(.2f, 1, 1) > settings.Force(.2f, 0, 1), "damping opposes motion");
Check(settings.Force(0, 20, 1) == settings.ReliefN && settings.Force(.4f, 1, 2) == 4 * settings.Force(.2f, 1, 1), "relief and geometric scaling");

static Body Lander(float speed) => new()
{
    Linear = -Vector3.UnitY * speed, InverseMass = 1 / 15700f, WorldInverseInertia = Matrix4x4.CreateScale(1 / 53000f)
};

static Contact Foot(float x, float z, float depth, float tilt = 0) => new()
{
    Arm = new Vector3(x, -2.4f, z), Normal = Vector3.Normalize(new Vector3(tilt, 1, 0)),
    Axis = Vector3.UnitY, Stroke = depth, Scale = 1
};

const float dt = 1 / 60f;
Settling rest = default;
bool Quiet(int steps)
{
    for (int i = 0; i < steps; i++)
        if (rest.Update(dt, 4, Vector3.Zero, Vector3.Zero)) return true;
    return false;
}
Check(!Quiet(50) && !rest.Update(dt, 2, default, default) && !Quiet(50), "losing support restarts settling");
Check(!rest.Update(dt, 4, .003f * Vector3.UnitX, default) && !Quiet(50), "sliding restarts settling");
Check(!rest.Update(dt, 4, default, .002f * Vector3.UnitY) && !Quiet(50), "rotation restarts settling");
Check(!rest.Update(dt, 4, new Vector3(float.NaN), default) && !Quiet(50), "invalid velocity prevents sleep");
Check(Quiet(12) && !Quiet(1), "one quiet second allows sleep once");

Body body = Lander(3);
Contact[] feet = [Foot(2, 0, -.4f)];
Contact.Solve(ref body, feet, settings, dt);
Check(body.Linear.Y == -3 && body.Angular == Vector3.Zero, "airborne");
feet[0] = Foot(2, 0, .01f, .15f);
body.Linear.X = 3;
Contact.Solve(ref body, feet, settings, dt);
Check(body.Angular.Z > 0 && body.Linear.X < 3 && body.Linear.Y > -3, "sloped oblique impact produces torque and slows drift");
float normal = Vector3.Dot(feet[0].Impulse, feet[0].Normal);
Check((feet[0].Impulse - normal * feet[0].Normal).Length() <= settings.Friction * normal + .001f, "friction cone");
body = Lander(1);
body.Angular.Z = .5f;
feet = [Foot(-2, 0, .05f), Foot(2, 0, .05f)];
Contact.Solve(ref body, feet, settings, dt);
Check(feet[0].Impulse.Y > feet[1].Impulse.Y, "rotating vessel loads descending foot");
body = Lander(2);
feet = [Foot(-1, 0, .1f), Foot(3, 0, .1f)];
Contact.Solve(ref body, feet, settings, dt);
Check(feet[0].Impulse.Y > feet[1].Impulse.Y, "offset centre shifts load");

(float peak, float final, float pressure) Drop(float speed, float step, float gravity, Settings s)
{
    var craft = Lander(speed);
    float depth = -.2f, peak = 0, pressure = 0;
    Contact[] contacts = new Contact[4];
    for (int k = 0; k < 6 / step; k++)
    {
        craft.Linear.Y -= gravity * step;
        for (int j = 0; j < 4; j++)
        {
            float x = (j & 1) == 0 ? -2 : 2, z = j < 2 ? -2 : 2;
            contacts[j] = Foot(x, z, depth);
            contacts[j].Axis = Vector3.Normalize(new Vector3(-x * .19f, 1, -z * .19f));
        }
        Contact.Solve(ref craft, contacts, s, step);
        pressure = Math.Max(pressure, contacts.Max(c => c.Pressure(s, step)));
        depth -= craft.Linear.Y * step / contacts[0].Axis.Y;
        peak = Math.Max(peak, depth);
        if (depth >= s.TravelM) break;
    }
    Console.WriteLine($"drop {speed} m/s at g={gravity} peak {peak:F3} m, final {depth:F3} m, {pressure / 1e6:F2} MPa");
    return (peak, depth, pressure);
}

var soft = Drop(3, dt, 1.62f, settings);
Check(soft.peak < settings.TravelM && soft.pressure < 65e6 && soft.final > 0 && soft.final < soft.peak, "Luna soft landing settles");
Check(Math.Abs(Drop(3, dt / 2, 1.62f, settings).peak - soft.peak) < .05f, "step convergence");
Check(Drop(3, dt, 1.62f, settings with { GasForceN = 52000 }).final < soft.final, "stiffer setting reduces sag");
Check(Drop(2, dt, 9.81f, settings).final > soft.final, "higher gravity increases sag");
var hard = Drop(10, dt, 1.62f, settings);
Check(hard.peak >= settings.TravelM || hard.pressure >= 65e6, "hard impact bottoms out or overloads");

// Small-angle pitch rig. COM is 1 m from the left foot and 3 m from the right.
// At rest the load split has to be 3:1 for the two opposing moments to cancel.
body = Lander(.5f);
float left = 0, right = 0;
for (int k = 0; k < 600; k++)
{
    body.Linear.Y -= 1.62f * dt;
    feet[0] = Foot(-1, 0, left);
    feet[1] = Foot(3, 0, right);
    Contact.Solve(ref body, feet, settings with { Friction = 0 }, dt);
    left -= body.Velocity(feet[0].Arm).Y * dt;
    right -= body.Velocity(feet[1].Arm).Y * dt;
}
float ratio = feet[0].Impulse.Y / feet[1].Impulse.Y;
Check(left > right && ratio is > 2.95f and < 3.05f && MathF.Abs(body.Angular.Z) < .001f,
    "offset centre settles with 3:1 support and greater compression on heavy side");
Check(MathF.Abs((feet[0].Impulse.Y + feet[1].Impulse.Y) / dt - 15700 * 1.62f) < 30,
    "settled reactions balance weight");
var stress = new Contact { Impulse = Vector3.UnitY * (260000 * dt), Scale = 1 };
Check(MathF.Abs(stress.Pressure(settings, dt) / 1e6f - settings.CrashMPa) < .001f, "260 kN corresponds to 65 MPa");

var master = new Trim(1.4f, .7f);
Check(Trim.Follow.Resolve(master) == new Trim(1.4f, .7f, .7f, .7f), "new leg follows both masters");
var trim = Trim.Follow.Set(true, .8f, master);
Check(trim.Resolve(master) == new Trim(.8f, .7f, .7f, .7f), "spring override leaves both valves linked");
trim = trim.Set(false, 1.5f, master) with { Compression = .25f };
Check(trim.Damping == .7f && trim.Resolve(new Trim(.6f, .4f)) == new Trim(.6f, .4f, .25f, .4f),
    "each leg and valve obeys its own master");
Check(trim.Resolve(new Trim(2, 2)) == new Trim(.8f, .7f, .25f, .7f),
    "raising a master restores earlier individual limits");
var resetSpring = trim with { Spring = Trim.Linked };
Check(resetSpring.Resolve(new Trim(2, 1)) == new Trim(2, .7f, .25f, .7f), "relink just the spring");
Check(Trim.Follow.Resolve(Trim.Nominal) == Trim.Unity, "neutral HUD leaves base settings intact");
var valves = new Trim(1, 1, 0, .5f).Resolve(Trim.Nominal);
float staticLoad = settings.Force(.35f, 0, 1);
Check(settings.Force(.35f, 1, 1, valves) == staticLoad &&
    Math.Abs(settings.Force(.35f, -.5f, 1, valves) - .5f * (staticLoad + settings.Force(.35f, -.5f, 1))) < .01f,
    "compression and rebound control different force branches");
Check(Lean.FromUp(Vector3.UnitX) == default && Lean.FromUp(-Vector3.UnitX).Angle == 180,
    "level and inverted readings");
var downhill = Lean.FromUp(Vector3.Normalize(new Vector3(1, -1, 1)));
Check(Math.Abs(downhill.Angle - 54.73561f) < .001f && downhill.Right > 0 && downhill.Forward > 0 &&
    Math.Abs(new Vector2(downhill.Right, downhill.Forward).Length() - downhill.Angle) < .001f,
    "bubble uses the map axes, points downhill and preserves total inclination");

var limited = new Trim(1, 1.4f, .7f, 1.2f);
Check(Trim.Follow.Resolve(limited) == new Trim(1, 1.4f, .7f, 1.2f),
    "per-direction masters independently control linked legs");
var local = new Trim(.8f, .9f, .85f, 1.1f);
Check(local.Resolve(limited) == new Trim(.8f, .9f, .7f, .9f),
    "both master valve and leg damping constrain each direction");
Check(local.Resolve(limited with { Damping = .3f }) == new Trim(.8f, .3f, .3f, .3f) &&
      local.Resolve(new Trim(1, 2)) == new Trim(.8f, .9f, .85f, .9f),
    "lowering and releasing the master restores valve limits");
Check(Trim.Follow.Resolve(limited with { Compression = 0 }) == new Trim(1, 1.4f, 0, 1.2f),
    "zero compression master preserves linked rebound");

// Compare the fast implicit root against a tightly converged reference including gaps,
// oblique effective masses, valve knees, tiny rates and hard travel limits.
var random = new Random(2381);
float worst = 0;
for (int sample = 0; sample < 12000; ++sample)
{
    float scale = .2f + random.NextSingle() * 4;
    float time = .001f + random.NextSingle() * .099f;
    float closing = (random.NextSingle() - .4f) * 40;
    float compliance = MathF.Pow(10, -6 + 5 * random.NextSingle());
    float depth = scale * (random.NextSingle() - .2f);
    var curve = new Trim(.1f + 1.9f * random.NextSingle(), 2, 2 * random.NextSingle(), 2 * random.NextSingle());
    var foot = new Contact { Stroke = depth, Scale = scale, PerLeg = curve };
    float actual = foot.Axial(settings, time, closing, compliance);
    float interval = depth < 0 && closing > 0 ? time + depth / closing : time;
    float start = Math.Max(depth, 0);
    float low = 0, high = depth + closing * time <= 0 ? 0 :
        interval * settings.Force(start + interval * closing, closing, scale, curve);
    float tolerance = MathF.Max(.0005f, high / 32768);
    for (int j = 0; j < 32; j++)
    {
        float midpoint = (low + high) * .5f;
        float rate = closing - compliance * midpoint;
        if (midpoint > interval * settings.Force(start + interval * rate, rate, scale, curve))
            high = midpoint;
        else low = midpoint;
    }
    float reference = (low + high) * .5f;
    float repeated = foot.Axial(settings, time, closing, compliance, actual);
    worst = MathF.Max(worst, MathF.Max(MathF.Abs(actual - reference), MathF.Abs(repeated - reference)) / tolerance);
}
Check(worst <= 1.02f, "12000 roots within bisection accuracy and float roundoff");

// Include changing the vessel and valve settings in an allocation-sensitive hot loop.
static float ExerciseSolver(Contact[] pads, Settings tuning)
{
    float total = 0;
    for (int j = 0; j < 256; ++j)
    {
        var craft = Lander(2);
        var limits = new Trim(1, (j % 101) / 100f, .75f, .5f);
        for (int i = 0; i < pads.Length; ++i)
        {
            pads[i] = Foot(i % 4 - 1.5f, i / 4 - 1.5f, .12f, .05f);
            pads[i].PerLeg = Trim.Follow.Resolve(limits);
        }
        Contact.Solve(ref craft, pads, tuning, dt);
        total += pads[0].Impulse.Y;
    }
    return total;
}
var pads = new Contact[16];
ExerciseSolver(pads, settings);
long allocated = GC.GetAllocatedBytesForCurrentThread();
float response = ExerciseSolver(pads, settings);
allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
Check(response > 0 && float.IsFinite(response) && allocated == 0, "16 moving legs with live limit changes allocate zero managed bytes");

MarkChecks.Run();
