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
