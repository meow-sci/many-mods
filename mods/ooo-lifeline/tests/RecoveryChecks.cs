using System.Numerics;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Scene = OutOfOptions.Lifeline.Contacts;
using Sample = KSA.SplineRenderer.TRSComponents;

internal static partial class Checks
{
    private static void RecoveryChecks()
    {
        FrictionChecks();
        // Two abutting shells. The easiest escape at their shared edge leads
        // inside the other part. Both ends stay fixed throughout recovery.
        var p = new float3[Cable.N+1];
        var previous = new float3[p.Length];
        var rings = new Sample[40];
        int trapped = 0, clipped = 0;
        var faces = new HullIndex.Face[26];
        faces[0] = new(Vector3.UnitX,.65f);
        faces[1] = new(-Vector3.UnitX,.65f);
        for (int i = 0; i < 24; ++i)
        {
            float angle = i*MathF.Tau/24;
            faces[i+2] = new(new Vector3(0,MathF.Cos(angle),MathF.Sin(angle)),.65f);
        }
        for (int k = 0; k < 200; k++)
        {
            var scene = new Scene();
            var size = new Vector3(.65f,.65f,.85f);
            var origin = new Vector3((k%10-5)*.017f,0,0);
            var a = Solid(new Vector3(2.35f,-.73f,0),size);
            var b = Solid(new Vector3(3.65f,-.73f,0),size);
            if (k >= 100) a.Faces = b.Faces = faces;
            if (k%2 == 0)
                scene.Include(new HullIndex([a,b]),origin,Quaternion.Identity,null,0);
            else
            {
                scene.Include(new HullIndex([a]),origin,Quaternion.Identity,null,0);
                scene.Include(new HullIndex([b]),origin,Quaternion.Identity,null,1);
            }
            for (int i = 0; i <= Cable.N; ++i)
                previous[i] = p[i] = new float3(i*.25f,-(.16f+.051f*(k/10%10))*Math.Max(0,1-Math.Abs(12-i)*.2f),0);
            scene.Project(p,previous);
            if (p[0] != default || p[^1] != new float3(6,0,0) || !p.AsSpan().SequenceEqual(previous))
                throw new Exception("moved pin or injected velocity during recovery");
            for (int i = 1; i < p.Length; i++)
                if (scene.Cast(p[i-1],p[i],.012f,out _)) { trapped++; break; }
            for (int count = 20; count <= 40; count += 20)
            {
                SleeveSampler.Build(p,rings.AsSpan(0,count));
                for (int i = 1; i < count; i++)
                    if (scene.Cast(rings[i-1].Position,rings[i].Position,.012f,out _)) { clipped++; break; }
            }
        }
        Check(trapped == 0 && clipped == 0,$"200 motionless seams, {trapped} trapped, {clipped} clipped at rendered radius");
    }

    private static void FrictionChecks()
    {
        var n = float3.UnitY;
        var incoming = new float3(.02f,-.01f,0);
        var glancing = Scene.Friction(incoming,n,.001f);
        var hard = Scene.Friction(new float3(.02f,-.03f,0),n,.001f);
        Check(glancing.Y == 0 && hard.X < glancing.X && glancing.X < incoming.X && hard.X > 0,
            "harder hits shed more slip without reversing travel");
        var release = new float3(.02f,.003f,0);
        Check(Scene.Friction(release,n,.003f) == release, "separating motion is free");
        var skid = new float3(.02f,0,0);
        for (int i = 0; i < 40; ++i) skid = Scene.Friction(skid,n,.002f);
        Check(skid == default,"sustained surface contact stops sliding");
        var p = new float3[Cable.N+1];
        var prev = new float3[p.Length];
        var scene = new Scene();
        var hull = new HullIndex([Solid(new Vector3(3,-.5f,0),new Vector3(.8f,.5f,.8f))]);
        var drift = new float3(.003f,0,0);
        var spin = new float3(0,-.002f,0);
        scene.Include(hull,default,Quaternion.Identity,null,0,drift,spin);
        for (int i = 0; i < p.Length; ++i)
        {
            p[i] = new float3(i*.25f,.020f,0);
            prev[i] = p[i]-drift-float3.Cross(spin,p[i])-incoming;
        }
        scene.Project(p,prev);
        var expected = drift+float3.Cross(spin,p[12])+glancing;
        Check((p[12]-prev[12]-expected).Length() < 1e-6f,
            "surface friction uses relative speed on a translating and rotating hull");
    }
}
