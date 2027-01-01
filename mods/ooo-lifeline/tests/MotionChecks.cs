using System.Numerics;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Scene = OutOfOptions.Lifeline.Contacts;

internal static partial class Checks
{
    static void MotionChecks()
    {
        var rng = new Random(425);
        float worst = 0, worstRatio = 0;
        for (int k = 0; k < 192; k++)
        {
            var cable = new Cable();
            var end = float3.NormalizeOrZero(new float3(rng.NextSingle()-.5f,rng.NextSingle()-.5f,rng.NextSingle()-.5f))*(1+8*rng.NextSingle());
            float length = end.Length()+.1f+4.9f*rng.NextSingle();
            float mid = 0, late = 0;
            float rigidity = k >= 96 ? (k-95)*.002f : (k%4) switch { 0 => 0, 1 => .68f, 2 => 1, _ => rng.NextSingle() };
            for (int i = 0; i < 900; ++i)
            {
                cable.Step(end,length,1f/90,null,rigidity);
                if (i >= 90 && i < 180) mid = Math.Max(mid,cable.RmsSpeed());
                if (i >= 810) late = Math.Max(late,cable.RmsSpeed());
            }
            worst = Math.Max(worst,late);
            worstRatio = Math.Max(worstRatio,late/Math.Max(.1f,mid));
        }
        Check(worst < .1f && worstRatio < .6f,$"192 stationary lines worst late RMS {worst:F4}, ratio {worstRatio:F3}");
        // A slack line with stationary pins must not pump energy into its own waves.
        foreach (string mode in new[]{"static","turn","wrap","payout","shorten","tank"})
        {
            var line = new Cable();
            var scene = new Scene();
            var hull = new HullIndex([Solid(new Vector3(1.5f,mode=="tank" ? 1.1f : 0,0),new Vector3(.6f,.8f,.6f))]);
            var before = new float3[25];
            const int hz = 90;
            double sum = 0, late = 0;
            float peak = 0, distance = 0;
            int changes = 0;
            for (int i = -180; i < 450; i++)
            {
                scene.Reset();
                if (mode=="tank" || (mode=="wrap" && i>=0)) scene.Include(hull,default,Quaternion.Identity,null,0);
                float f = Math.Clamp(i/45f,0,1);
                var pin = new float3(mode=="shorten" ? 5-2*f : 3,
                    mode=="turn" ? MathF.Sin(f*MathF.PI)*.4f : 0,0);
                float length = mode=="payout" ? 3+2*f : 5;
                line.Nodes.CopyTo(before,0);
                line.Step(pin,length,1f/hz,scene);
                if (i < 0) continue;
                distance = 0;
                for (int j = 1; j <= Cable.N; j++)
                {
                    var speed = (line.Nodes[j]-before[j]).Length()*hz;
                    distance += (line.Nodes[j]-line.Nodes[j-1]).Length();
                    if (j == Cable.N) break;
                    if (speed > 5) changes++;
                    peak = MathF.Max(speed,peak);
                    if (i < 90) sum += speed*speed;
                    if (i >= 360) late += speed*speed;
                }
            }
            Check(Math.Sqrt(late/2070) < .1 && peak < 6 && Math.Abs(distance-5) < .08,$"{mode}: peak {peak:F3} RMS {Math.Sqrt(sum/2070):F3} late {Math.Sqrt(late/2070):F3} m/s, jumps {changes}, arc {distance:F3}");
        }
    }
}
