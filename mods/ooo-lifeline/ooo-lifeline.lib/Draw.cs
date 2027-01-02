using Brutal.Numerics;
using HarmonyLib;
using KSA;
using RenderCore;

namespace OutOfOptions.Lifeline;

[HarmonyPatch(typeof(Universe), nameof(Universe.UpdateRenderData))]
internal static class Draw
{
    internal static PbrMaterialReference? Material;
    internal static int Triangles;
    private static readonly float4 White = new(1,1,1,0);

    static void Postfix(IViewport viewport, int frameIndex)
    {
        if (!viewport.IsMain()) return;
        Triangles = 0;
        if ((Lifelines.Lines.Count == 0 && Lifelines.Returns.Count == 0) || !viewport.HasAny(ViewportOptionFlags.RenderPartModels)) return;
        var mat = Material;
        if (mat?.DiffuseReference?.Value == null || mat.NormalReference?.Value == null || mat.PBRMap?.Value == null) return;
        using var zone = Lifelines.Rows.Cpu(2);
        var data = new SplineRenderer.PerDrawData
        {
            AlbedoTextureIndex = mat.DiffuseReference.Value.BindlessHandle,
            NormalTextureIndex = mat.NormalReference.Value.BindlessHandle,
            PbrTextureIndex = mat.PBRMap.Value.BindlessHandle
        };
        var camera = viewport.GetCamera();
        Vehicle? lastShip = null, lastSource = null;
        double4x4 targetMatrix = default, sourceMatrix = default;
        foreach (var line in Lifelines.Lines)
        {
            if (line.Waiting || !line.Source.Valid || !line.Anchor.Valid) continue;
            var ship = line.Anchor.Ship;
            if (lastShip != ship)
            {
                targetMatrix = ship.GetMatrixAsmb2Ego(camera);
                lastShip = ship;
            }
            var origin = line.Point.Transform(targetMatrix);
            if (origin.Length() > 160 || camera.IsSphereOutsideFrustum(origin, line.Length + 2)) continue;
            if (lastSource != line.Source.Ship)
            {
                lastSource = line.Source.Ship;
                sourceMatrix = lastSource.GetMatrixAsmb2Ego(camera);
            }
            var end = line.Begin.Transform(sourceMatrix);
            var orientation = line.Anchor.Orientation;
            Submit(line, float3.Pack(origin), float3.Pack(end), orientation, viewport, frameIndex, data);
        }
        foreach (var reel in Lifelines.Returns)
        {
            if (!reel.Source.Valid) continue;
            var point = reel.Source.Point.Transform(reel.Source.Ship.GetMatrixAsmb2Ego(camera));
            if (point.Length() > 160) continue;
            Submit(null,float3.Pack(point),float3.Pack(point),reel.Orientation,viewport,frameIndex,data,reel);
        }
    }

    internal static void Path(Line line, float3 bar, float3 suit, doubleQuat orientation, Span<float3> path)
    {
        var across = float3.Pack(double3.UnitX.Transform(orientation));
        var outwards = float3.Pack((-double3.UnitZ).Transform(orientation));
        var clip = bar;
        if (!line.Latched)
        {
            // Ballistic arch, with a travelling twist that peels off the reel.
            float t = line.Progress;
            float arch = 4*t*(1-t);
            clip = suit + (bar-suit)*t + outwards*(arch*Math.Min(.8f, .16f*line.Length));
            for (int i = 0; i <= Cable.N; ++i)
            {
                float u = (float)i/Cable.N;
                float phase = MathF.Tau * (2*u + t);
                var curl = across*MathF.Cos(phase) + outwards*MathF.Sin(phase);
                var coil = line.Cable.Nodes[i] - line.Cable.Nodes[Cable.N]*u;
                path[i] = clip + (suit-clip)*u + curl*(.15f*arch*MathF.Sin(u*MathF.PI)) + coil*(t*t);
            }
        }
        else
        {
            for (int i = 0; i <= Cable.N; ++i) path[i] = bar + line.Cable.Nodes[i];
        }
        path[0] = clip;
        path[Cable.N] = suit;
    }

    private static void Submit(Line? line, float3 bar, float3 suit, doubleQuat orientation,
        IViewport viewport, int frameIndex, SplineRenderer.PerDrawData data, Rewind? reel = null)
    {
        Span<float3> path = stackalloc float3[Cable.N+1];
        if (reel != null) reel.Sample(suit,path);
        else Path(line!,bar,suit,orientation,path);
        var clip = path[0];
        var across = float3.Pack(double3.UnitX.Transform(orientation));
        var outwards = float3.Pack((-double3.UnitZ).Transform(orientation));
        float range = clip.Length();
        bool close = range < 24;
        path[0] = clip + outwards*.078f;
        if (line != null && !line.Source.IsSpool)
        {
            var start = new Anchor(line.Source.Ship,line.Source.Rail).Orientation;
            var up = float3.Pack((-double3.UnitZ).Transform(start));
            if (suit.Length() <= 48) Carabiner(suit, float3.Pack(double3.UnitX.Transform(start)), up, 0);
            suit += up*.078f;
        }
        path[Cable.N] = suit;
        if (reel != null || line!.Progress > 0)
            Sweep(path, close ? 40 : 20, close ? 8 : 5, .012f, 1, 1, White);

        if (range > 48) return;
        // Rounded D spine and a separately sleeved sprung gate. The opening
        // encircles the 34 mm rail, perpendicular to its local Y axis.
        Carabiner(clip, across, outwards, reel != null ? 1 : Math.Clamp((1-line!.Progress)*10, 0, 1));

        void Carabiner(float3 pin, float3 width, float3 nose, float open)
        {
            float3 At(float x, float y) => pin + width*x + nose*y;
            Sweep([At(.036f,.055f), At(.021f,.078f), At(-.013f,.079f), At(-.029f,.057f),
                At(-.037f,.003f), At(-.029f,-.026f), At(.003f,-.034f), At(.032f,-.019f), At(.036f,.002f)],
                22, 7, .0075f, 0, 1, White);
            Sweep([At(.036f,.055f), At(.036f-.029f*open,.001f+.01f*open)], 2, 8, .0095f, 0, 0, White);
        }

        void Sweep(ReadOnlySpan<float3> points, int count, int sides, float radius, int x, int y, float4 tint)
        {
            Span<SplineRenderer.TRSComponents> samples = stackalloc SplineRenderer.TRSComponents[count];
            SleeveSampler.Build(points, samples);
            float length = 0;
            for (int i = 1; i < count; ++i) length += (samples[i].Position - samples[i-1].Position).Length();
            if (!(length > .001f)) return;
            var patch = new SplineRenderer.AtlasPatch(new float2((x*256+8)/512f, (y*256+8)/512f),
                new float2(240/512f, 0), new float2(0, 240/512f));
            SplineRenderer.AddTube(samples, tint, new float2(1, x == 1 ? length/.21f : 1),
                radius, sides, in data, viewport, frameIndex, patch);
            Triangles += (count-1)*sides*2;
        }
    }
}
