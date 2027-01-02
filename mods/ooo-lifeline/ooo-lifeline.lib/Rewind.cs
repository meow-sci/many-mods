using Brutal.Numerics;
using KSA;

namespace OutOfOptions.Lifeline;

// Capture once at release. The old ship may stage or disappear immediately.
// Draw a shrinking suffix of this curve in the moving spool's own frame.
internal sealed class Rewind
{
    internal readonly Source Source;
    private readonly float3[] offsets = new float3[Cable.N+1];
    private readonly doubleQuat rotation;
    private readonly float duration;
    private float progress;

    internal Rewind(Line line)
    {
        Source = line.Source;
        duration = .28f + .04f*line.Length*line.Progress;
        var inverse = Source.Ship.Body2Cce.Inverse();
        rotation = inverse*line.Anchor.Orientation;
        Draw.Path(line,-float3.Pack(line.Delta),default,line.Anchor.Orientation,offsets);
        for (int i = 0; i < Cable.N; i++)
            offsets[i] = float3.Pack(double3.Unpack(offsets[i]).Transform(inverse));
    }

    internal bool Advance(float dt) => (progress += dt/duration) >= 1;
    internal doubleQuat Orientation => Source.Ship.Body2Cce*rotation;

    internal void Sample(float3 origin,Span<float3> path)
    {
        var pose = Source.Ship.Body2Cce;
        for (int i = 0; i <= Cable.N; i++)
        {
            float u = i + (Cable.N-i)*progress;
            int j = Math.Min((int)u,Cable.N-1);
            var point = offsets[j]+(offsets[j+1]-offsets[j])*(u-j);
            path[i] = origin+float3.Pack(double3.Unpack(point).Transform(pose));
        }
    }
}
