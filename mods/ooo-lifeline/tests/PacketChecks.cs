using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Scene = OutOfOptions.Lifeline.Contacts;

internal static partial class Checks
{
    private static void PacketChecks()
    {
        var points = new Vector3[Cable.N+1];
        for (int i = 0; i <= Cable.N; ++i) points[i] = new Vector3(i*.25f,0,0);
        var packets = new HullIndex.Packet[HullIndex.Packets];
        var shapes = new[] { Solid(new Vector3(.125f,1,0),new Vector3(.05f)) };
        var hull = new HullIndex(shapes);
        Check(hull.Candidates(points,null,packets) == 0 &&
            hull.CastPacket(in packets[0],Vector3.UnitY,Vector3.UnitY+points[1],null,0,out _),
            "corrected segment outside a clear packet still checks the hull");
        shapes[0].Center.Y = 0;
        hull.Refit();
        Check(hull.Candidates(points,null,packets) == 1,"refit invalidates a cached empty region");
        var overflow = new HullIndex.Solid[24];
        for (int i = 0; i < overflow.Length; i++)
            overflow[i] = Solid(new Vector3(i*.04f,.08f,0),new Vector3(.01f));
        overflow[^1] = Solid(new Vector3(.95f,0,0),new Vector3(.01f));
        hull = new HullIndex(overflow);
        Check((hull.Candidates(points,null,packets)&8) != 0 && packets[0].Count < 0 &&
            hull.CastPacket(in packets[0],points[3],points[4],null,0,out _),
            "overflow on replacement hull retains the last leaf");

        // Launch at different times so that simultaneous sleeves need
        // different numbers of ticks. Move and swap hulls during projection.
        var queue = new Cable.Batch();
        Cable[] solo = [new(), new(), new(), new()];
        Cable[] group = [new(), new(), new(), new()];
        Scene[] scenes = [new(), new(), new(), new()];
        var body = new HullIndex([Solid(new Vector3(3,0,0),new Vector3(.3f,.65f,.32f))]);
        for (int i = 0; i < 1200; i++)
        {
            int count = 1+i/75%4;
            for (int j = 0; j < count; j++)
            {
                var scene = scenes[j];
                scene.Reset();
                float phase = (i+j)*.014f;
                var origin = new Vector3(0,MathF.Sin(phase)*1.2f,0);
                scene.Include(i%100 < 80 ? body : hull,origin,
                    Quaternion.CreateFromAxisAngle(Vector3.UnitX,phase),null,j);
                var target = new float3(6,MathF.Sin(phase),.35f);
                float dt = i%75 == 0 ? (j+1)/270f : 1f/60;
                float length = i%115 < j ? 5 : 8;
                solo[j].Step(target,length,dt,scene);
                queue.Add(group[j],target,length,dt,scene,.68f);
            }
            queue.Flush(.68f);
            for (int j = 0; j < count; j++)
                if (!MemoryMarshal.AsBytes(group[j].Nodes.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(solo[j].Nodes.AsSpan())) ||
                    group[j].ContactCount != solo[j].ContactCount || group[j].RmsSpeed() != solo[j].RmsSpeed())
                    throw new Exception($"staggered batch mismatch at frame {i}, cable {j}");
        }
        Check(!queue.Pending,"1,200 staggered frames match scalar motion and contacts");
    }
}
