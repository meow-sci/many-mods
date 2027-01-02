using System.Diagnostics;
using System.Numerics;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Scene = OutOfOptions.Lifeline.Contacts;

internal static partial class Checks
{
    static HullIndex.Solid Solid(Vector3 c, Vector3 h, float yaw = 0) =>
        new(c,h,HullIndex.Solid.Box(h),Quaternion.CreateFromAxisAngle(Vector3.UnitZ,yaw));

    static Scene Obstacles(int count, bool crossing)
    {
        var shapes = new HullIndex.Solid[count];
        for (int i = 0; i < count; ++i)
            shapes[i] = Solid(new Vector3(i%16-8,i/16%16-8,3+i/256),new Vector3(.32f),i*.08f);
        if (crossing) shapes[0] = Solid(new Vector3(3,0,0),new Vector3(.52f,.48f,.36f));
        var scene = new Scene();
        scene.Include(new HullIndex(shapes),default,Quaternion.Identity,null,0);
        return scene;
    }

    static void CableChecks()
    {
        var scene = Obstacles(1024,true);
        var end = new float3(6,0,0);
        Check(scene.Cast(default,end,0,out _) && !scene.Cast(default,new float3(2,0,0),0,out _),
            "LOS stops at target and rejects occluded rail");
        var cable = new Cable();
        cable.Step(end,6,1f/60,scene);
        var path = cable.Route;
        Check(!path.Blocked && path.Count >= 4 && path.Distance > 6 && path.Wrapped > 0 &&
            Math.Abs((end-path.StartPin).Length()+path.Wrapped-path.Distance)<.0001f,
            $"wrap {path.Distance:F3} m, ship-side pin at {path.StartPin}, {path.Wrapped:F3} m charged");
        for (int j = 0; j < Cable.N; j++)
            if (scene.Cast(cable.Nodes[j],cable.Nodes[j+1],.012f,out _)) throw new Exception("taut segment in hull");
        var thin = new Scene();
        thin.Include(new HullIndex([Solid(new Vector3(3.125f,0,0),new Vector3(.003f,.05f,.15f),.52f)]),
            default,Quaternion.Identity,null,1);
        Check(thin.Cast(new float3(3,0,0),new float3(3.25f,0,0),0,out _),"6 mm angled obstacle between samples");
        cable.Step(end,6,1f/60,thin);
        Check(!path.Blocked && path.EndPin.Length()>0,"source-side pin and rotated collider");
        cable.Step(end,6,1f/60,Obstacles(1,false));
        Check(path.Wrapped==0 && path.Count==2 && path.StartPin==default && path.EndPin==default,"unwrap restores both pins");
        var testLine = new Line(default,default,2.5f);
        testLine.TakeUp(2.5f,2.5f,1f/60);
        testLine.TakeUp(3.15f,2.5f,1f/60);
        Check(testLine.SolverLength > 3.12f && testLine.SolverLength < 3.15f,
            "a newly discovered hull bend takes up at reel speed");
        for(int i=0;i<30;i++) testLine.TakeUp(3.15f,2.5f,1f/60);
        Check(testLine.SolverLength==2.5f,"temporary bend allowance clears");
        testLine.TakeUp(3.5f,3.5f,1f/60);
        Check(testLine.SolverLength==2.5f,"ordinary outward motion never adds slack");
        float reel = 50, slide = 0;
        for(int i=0;i<2000;i++)
        {
            float before = reel;
            reel = Line.Reel(reel,-1,1f/60);
            if (before-reel > .0251f) throw new Exception("unbounded reel");
            slide = Line.Glide(slide,i<1000 ? 10 : -10,.938f,1f/60);
            if (Math.Abs(slide)>.9381f) throw new Exception("crossed ferrule");
        }
        Check(Math.Abs(slide+.938f)<.0001f && reel == .5f && Line.Reel(49.99f,70,1f/60)==50,
            "clip clearance, 0.5 to 50 m spool limits and bounded retraction");
        float Bend(float rigidity)
        {
            var c = new Cable();
            float sum = 0;
            for(int i=0;i<600;i++)
            {
                c.Step(new float3(3,MathF.Sin(i*.075f),MathF.Cos(i*.06f)),5,1f/60,null,rigidity);
                for (int j=1;j<Cable.N;j++) sum += (c.Nodes[j-1]-2*c.Nodes[j]+c.Nodes[j+1]).LengthSquared();
            }
            return sum;
        }
        float loose = Bend(0), firm = Bend(.68f);
        Check(firm < loose,$"squared curvature {loose:F1} loose vs {firm:F1} default");
        RecoveryChecks();
        Stress();
        foreach (int n in new[] { 1, 64, 1024, 4096 })
        {
            Bench(Obstacles(n,false),n,0);
            Bench(Obstacles(n,true),n,1);
            Bench(Obstacles(n,true),n,2);
            Bench(Obstacles(n,true),n,3);
        }
    }

    private static void Stress()
    {
        var rng = new Random(254);
        int hit = 0, wrapped = 0, crossing = 0, slack = 0;
        var cable = new Cable();
        for (int i=0;i<1000;i++)
        {
            var hull = new Scene();
            var half = new Vector3(.12f+rng.NextSingle(),.3f+rng.NextSingle(),.4f+rng.NextSingle());
            var shape = Solid(new Vector3(3,.35f*(rng.NextSingle()-.5f),0),half,MathF.Tau*rng.NextSingle());
            if (i>=500)
            {
                float r = .4f + rng.NextSingle();
                shape.Half = new(r,1.1f,r);
                shape.Faces = new HullIndex.Face[26];
                shape.Faces[0] = new(Vector3.UnitY,1.1f);
                shape.Faces[1] = new(-Vector3.UnitY,1.1f);
                for (int j = 0;j<24;j++)
                {
                    float t = j*MathF.Tau/24;
                    shape.Faces[j+2] = new(new Vector3(MathF.Cos(t),0,MathF.Sin(t)),r);
                }
            }
            hull.Include(new HullIndex([shape]),default,Quaternion.Identity,null,0);
            var end = new float3(6,rng.NextSingle()-.5f,rng.NextSingle()-.5f);
            if (!hull.Cast(default,end,0,out _)) continue;
            ++hit;
            cable.Step(end,6,1f/60,hull);
            if (!cable.Route.Blocked) wrapped++;
            for (int j=0;j<Cable.N;j++)
                if (hull.Cast(cable.Nodes[j],cable.Nodes[j+1],.012f,out _)) { crossing++; break; }
            for (int k=0;k<30;k++)
            {
                cable.Step(end,8,1f/60,hull);
                for (int j=0;j<Cable.N;j++)
                    if (hull.Cast(cable.Nodes[j],cable.Nodes[j+1],.012f,out _)) { slack++; break; }
            }
        }
        Check(hit == 1000 && wrapped == hit && crossing == 0 && slack == 0, $"Angled solids: {hit} crossings, {wrapped} solved, {crossing} still crossing, {slack} residual slack contacts / {30*hit} frames");
    }

    private static void Bench(Scene scene,int solids,int mode)
    {
        var c = new Cable[] { new(),new(),new(),new() };
        const int samples = 2000;
        long[] ticks = new long[samples];
        int hits = 0;
        long bytes = 0;
        for(int i=-100; i<samples; ++i)
        {
            if (i==0) bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            if (mode==3)
            {
                for (int j=0;j<64;++j)
                    if (scene.Cast(default,new float3(6,j*.032f,0),0,out _)) hits++;
            }
            else for (int j=0;j<4;j++)
            {
                var p = new float3(6,MathF.Sin((i+j)*.02f)*.15f,0);
                c[j].Step(p,mode == 2 ? 8 : 6,1f/60,scene);
                hits += c[j].ContactCount;
            }
            if (i>=0) ticks[i] = Stopwatch.GetTimestamp()-start;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread()-bytes;
        Array.Sort(ticks);
        double us = 1e6/Stopwatch.Frequency;
        string what = mode switch { 0 => "4 open", 1 => "4 wrapped", 2 => "4 slack", _ => "64 LOS" };
        Check(allocated == 0,$"{solids,4} shapes {what,10} median {ticks[samples/2]*us:F2} us p95 {ticks[samples*95/100]*us:F2} us, {allocated} B, {hits} contacts");
    }
}
