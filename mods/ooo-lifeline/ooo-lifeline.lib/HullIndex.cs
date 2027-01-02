using System.Numerics;
using System.Runtime.CompilerServices;
using KSA;

namespace OutOfOptions.Lifeline;

// Assembly-space copies. The worker's BigCompound is recentered and its buffers
// can be replaced while the player is clicking on a marker. Never hold a handle.
internal sealed class HullIndex
{
    internal readonly record struct Face(Vector3 N, float D);
    internal struct Solid
    {
        internal ColliderModule? Module;
        internal Vector3 Center, Half;
        internal Quaternion Rotation;
        internal float Scale;
        internal Face[] Faces;

        internal Solid(Vector3 center, Vector3 half, Face[] faces, Quaternion rotation)
        {
            Center = center;
            Half = half;
            Faces = faces;
            Rotation = rotation;
            Scale = 1;
        }

        internal static Face[] Box(Vector3 h) =>
            [new(Vector3.UnitX,h.X),new(-Vector3.UnitX,h.X),new(Vector3.UnitY,h.Y),
             new(-Vector3.UnitY,h.Y),new(Vector3.UnitZ,h.Z),new(-Vector3.UnitZ,h.Z)];

        // Circumscribed 24-gon. Maximum radial overestimate at a side is 0.87%.
        internal static Face[] Round(float radius, float half, bool dome)
        {
            const int sides = 24;
            int rings = dome ? 5 : 1;
            var f = new Face[sides*rings+2];
            f[0] = new(Vector3.UnitY,half + (dome ? radius : 0));
            f[1] = new(-Vector3.UnitY,f[0].D);
            for (int i = 0; i < sides; i++)
            {
                var (x,z) = MathF.SinCos(MathF.Tau*i/sides);
                for (int j = 0; j < rings; j++)
                {
                    var (y,r) = MathF.SinCos((j-rings/2)*MathF.PI/6);
                    f[2+i*rings+j] = new(new Vector3(r*x,y,r*z), radius + half*Math.Abs(y));
                }
            }
            return f;
        }

        // A station can repeat the same rail, truss and tank thousands of times.
        // All instances of one template share the immutable planes.
        private sealed record Profile(Vector3 Half, Face[] Faces);
        private static readonly ConditionalWeakTable<ColliderTemplate,Profile> Profiles = new();

        internal static Solid Create(ColliderModule c)
        {
            var profile = Profiles.GetValue(c.ShapeTemplate,Describe);
            return new(c.PositionVehicleAsmb.ToBepu(),profile.Half,profile.Faces,c.Collider2VehicleAsmb.ToBepu())
                { Module = c, Scale = (float)c.Scale };
        }

        private static Profile Describe(ColliderTemplate template)
        {
            Vector3 half;
            Face[] faces;
            switch (template)
            {
                case BoxColliderTemplate b:
                    half = new Vector3((float)(double)b.LengthX,(float)(double)b.LengthY,(float)(double)b.LengthZ)*.5f;
                    faces = Box(half);
                    break;
                case SphereColliderTemplate s:
                    half = new((float)(double)s.Radius);
                    faces = Round(half.X,0,true);
                    break;
                case CylinderColliderTemplate y:
                    float r = (float)(double)y.Radius;
                    half = new(r,(float)(double)y.LengthY*.5f,r);
                    faces = Round(r,half.Y,false);
                    break;
                case CapsuleColliderTemplate k:
                    float radius = (float)(double)k.Radius;
                    half = new(radius,(float)(double)k.LengthY*.5f+radius,radius);
                    faces = Round(radius,half.Y-radius,true);
                    break;
                case ConvexHullColliderTemplate h:
                    ref readonly var hull = ref h.GetBaseHull();
                    hull.ComputeBounds(Quaternion.Identity,out var lo,out var hi);
                    half = Vector3.Max(-lo,hi);
                    faces = new Face[hull.FaceToVertexIndicesStart.Length];
                    for (int i = 0; i < faces.Length; i++)
                    {
                        int lane = i % Vector<float>.Count;
                        ref var p = ref hull.BoundingPlanes[i/Vector<float>.Count];
                        faces[i] = new(new(p.Normal.X[lane],p.Normal.Y[lane],p.Normal.Z[lane]),p.Offset[lane]);
                    }
                    break;
                default: throw new NotSupportedException(template.GetType().Name);
            }
            return new(half,faces);
        }

        internal readonly Vector3 Extent()
        {
            var m = Matrix4x4.CreateFromQuaternion(Rotation);
            return (Vector3.Abs(new Vector3(m.M11,m.M12,m.M13))*Half.X +
                    Vector3.Abs(new Vector3(m.M21,m.M22,m.M23))*Half.Y +
                    Vector3.Abs(new Vector3(m.M31,m.M32,m.M33))*Half.Z)*Scale;
        }
    }

    internal struct Hit
    {
        internal float Enter, Exit, Depth, StartDepth, EndDepth;
        internal Vector3 Normal;
        internal int Owner, FrameIndex;
    }

    private struct Branch
    {
        internal Vector3 Min, Max;
        internal int Next, Leaf;
    }

    private readonly struct Axis(int axis) : IComparer<Solid>
    {
        public int Compare(Solid a, Solid b) => a.Center[axis].CompareTo(b.Center[axis]);
    }

    private readonly Solid[] solids;
    private readonly Branch[] tree;
    private int used, cursor, lastStamp;
    private ModuleStateList? states;
    private static readonly ConditionalWeakTable<PartTree,HullIndex> Cache = new();
    internal static int Stamp;
    private static long nextGeneration;
    private long generation = Interlocked.Increment(ref nextGeneration);

    internal HullIndex(Solid[] shapes)
    {
        solids = shapes;
        tree = new Branch[2*shapes.Length];
        if (shapes.Length > 0) Split(0,shapes.Length);
    }

    private static HullIndex Build(PartTree parts)
    {
        if (!Module<ColliderModule>.TryGetFrom(parts.Modules, out var list)) return new([]) { states = parts.States };
        var modules = list.Modules;
        var a = new Solid[modules.Length];
        for (int i = 0; i < a.Length; ++i) a[i] = Solid.Create(modules[i]);
        return new(a) { states = parts.States };
    }

    internal static HullIndex For(Vehicle ship)
    {
        var parts = ship.Parts;
        var index = Cache.GetValue(parts, Build);
        if (index.states != parts.States)
        {
            Cache.Remove(parts);
            index = Cache.GetValue(parts, Build);
        }
        index.Refresh();
        return index;
    }

    // Rotating/translating the whole vessel costs nothing. Amortize articulated
    // subpart checks over eight dispatches, refitting only when a pose changes.
    private void Refresh()
    {
        if (lastStamp == Stamp || solids.Length == 0) return;
        lastStamp = Stamp;
        bool changed = false;
        int checks = Math.Min(solids.Length,Math.Max(16,(solids.Length+7)/8));
        for (int i = 0; i < checks; i++)
        {
            if (cursor == solids.Length) cursor = 0;
            ref var s = ref solids[cursor++];
            var module = s.Module!;
            var center = module.PositionVehicleAsmb.ToBepu();
            var rotation = module.Collider2VehicleAsmb.ToBepu();
            if (s.Center == center && s.Rotation == rotation && s.Scale == (float)module.Scale) continue;
            s.Center = center;
            s.Rotation = rotation;
            s.Scale = (float)module.Scale;
            changed = true;
        }
        if (changed) Refit();
    }

    internal void Refit()
    {
        for (int i = used-1; i >= 0; i--) Fit(i);
        generation = Interlocked.Increment(ref nextGeneration);
    }

    private void Fit(int i)
    {
        ref var b = ref tree[i];
        if (b.Leaf >= 0)
        {
            ref var s = ref solids[b.Leaf];
            var r = s.Extent();
            b.Min = s.Center-r;
            b.Max = s.Center+r;
            return;
        }
        ref var left = ref tree[i+1];
        ref var right = ref tree[left.Next];
        b.Min = Vector3.Min(left.Min,right.Min);
        b.Max = Vector3.Max(left.Max,right.Max);
    }

    private void Split(int start, int count)
    {
        int i = used++;
        tree[i].Leaf = count == 1 ? start : -1;
        if (count > 1)
        {
            var lo = solids[start].Center;
            var hi = lo;
            for (int j = start+1; j < start+count; j++)
            {
                lo = Vector3.Min(lo,solids[j].Center);
                hi = Vector3.Max(hi,solids[j].Center);
            }
            var d = hi-lo;
            solids.AsSpan(start,count).Sort(new Axis(d.X > d.Y ? d.X > d.Z ? 0 : 2 : d.Y > d.Z ? 1 : 2));
            Split(start,count/2);
            Split(start+count/2,count-count/2);
        }
        tree[i].Next = used;
        Fit(i);
    }

    // Cache tree indices only, never KSA objects. A packet covers four
    // consecutive edges in assembly space. The list follows tree order.
    internal const int Width = 4, Packets = Cable.N/Width;
    private const int Capacity = 8;
    [InlineArray(Capacity)]
    internal struct Leaves { private int first; }

    internal struct Packet
    {
        internal long Generation;
        internal Vector3 Low, High;
        internal int Count;
        internal Leaves Indices;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal readonly bool Covers(long stamp, Vector3 low, Vector3 high) =>
            Generation == stamp && Vector3.GreaterThanOrEqualAll(low,Low) && Vector3.LessThanOrEqualAll(high,High);
    }

    private void Collect(ref Packet packet, Vector3 low, Vector3 high)
    {
        var pad = new Vector3(.08f);
        packet.Low = low-pad;
        packet.High = high+pad;
        packet.Generation = generation;
        packet.Count = 0;
        for (int i = 0; i < used;)
        {
            ref readonly var node = ref tree[i];
            if (Outside(in node,packet.Low,packet.High)) { i = node.Next; continue; }
            if (node.Leaf >= 0)
            {
                // Overflow requests full traversal, never a truncated list.
                if (packet.Count == Capacity) { packet.Count = -1; return; }
                packet.Indices[packet.Count++] = i;
            }
            i++;
        }
    }

    internal int Candidates(ReadOnlySpan<Vector3> chain, Part? ignore, Span<Packet> packets)
    {
        int mask = 0;
        var margin = new Vector3(Contacts.Skin);
        for (int edge = 0; edge < Cable.N; edge += Width)
        {
            var a = chain[edge];
            var b = chain[edge+1];
            var c = chain[edge+2];
            var d = chain[edge+3];
            var e = chain[edge+4];
            var low = Vector3.Min(a,Vector3.Min(Vector3.Min(b,c),Vector3.Min(d,e)))-margin;
            var high = Vector3.Max(a,Vector3.Max(Vector3.Max(b,c),Vector3.Max(d,e)))+margin;
            ref var packet = ref packets[edge/Width];
            if (!packet.Covers(generation,low,high)) Collect(ref packet,low,high);
            if (packet.Count < 0)
            {
                mask |= 15 << edge;
                continue;
            }
            for (int i = 0; i < packet.Count; ++i)
            {
                ref readonly var node = ref tree[packet.Indices[i]];
                if (Outside(in node,low,high) || (ignore != null && solids[node.Leaf].Module?.Parent == ignore)) continue;
                for (int j = edge; j < edge+Width; ++j)
                    if (!Outside(in node,Vector3.Min(chain[j],chain[j+1])-margin,Vector3.Max(chain[j],chain[j+1])+margin))
                        mask |= 1 << j;
            }
        }
        return mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Outside(in Branch node, Vector3 low, Vector3 high) =>
        Vector3.GreaterThanAny(low,node.Max) || Vector3.LessThanAny(high,node.Min);

    // Clip the entire finite edge against expanded convex half-spaces. A
    // particle-only test would miss a thin antenna between two samples.
    internal bool Cast(Vector3 a, Vector3 b, float skin, Part? ignore, out Hit hit, int pinned = 0, Vector3 prior = default)
    {
        hit = default;
        var low = Vector3.Min(a,b)-new Vector3(skin);
        var high = Vector3.Max(a,b)+new Vector3(skin);
        for (int i = 0; i < used;)
        {
            ref var node = ref tree[i];
            if (Outside(in node,low,high))
            { i = node.Next; continue; }
            ++i;
            if (node.Leaf < 0) continue;
            ref readonly var s = ref solids[node.Leaf];
            if (ignore != null && s.Module?.Parent == ignore) continue;
            if (Clip(in s,a,b,skin,pinned,prior,out hit)) return true;
        }
        return false;
    }

    internal bool CastPacket(in Packet packet, Vector3 a, Vector3 b, Part? ignore, int pinned, out Hit hit)
    {
        var low = Vector3.Min(a,b)-new Vector3(Contacts.Skin);
        var high = Vector3.Max(a,b)+new Vector3(Contacts.Skin);
        // A correction to the preceding edge can invalidate these bounds.
        if (packet.Count < 0 || !packet.Covers(generation,low,high))
            return Cast(a,b,Contacts.Skin,ignore,out hit,pinned);
        for (int i = 0; i < packet.Count; ++i)
        {
            ref readonly var node = ref tree[packet.Indices[i]];
            if (Outside(in node,low,high)) continue;
            ref readonly var s = ref solids[node.Leaf];
            if (ignore != null && s.Module?.Parent == ignore) continue;
            if (Clip(in s,a,b,Contacts.Skin,pinned,default,out hit)) return true;
        }
        hit = default;
        return false;
    }

    private static bool Clip(in Solid s, Vector3 a, Vector3 b, float skin, int pinned, Vector3 prior, out Hit hit)
    {
        hit = default;
        var inverse = Quaternion.Conjugate(s.Rotation);
        var x = Vector3.Transform(a-s.Center,inverse);
        var y = Vector3.Transform(b-s.Center,inverse);
        float entry = 0, exit = 1, best = float.MaxValue;
        Vector3 normal = default;
        float startDepth = 0, endDepth = 0;
        foreach (ref readonly var face in s.Faces.AsSpan())
        {
            float depth = face.D*s.Scale+skin;
            float u = depth-Vector3.Dot(x,face.N);
            float v = depth-Vector3.Dot(y,face.N);
            if (u <= 0 && v <= 0) { exit = -1; break; }
            if (u <= 0) entry = Math.Max(entry,u/(u-v));
            else if (v <= 0) exit = Math.Min(exit,u/(u-v));
            if (entry >= exit) break;
            if ((pinned == 1 && u > 0) || (pinned == 2 && v > 0)) continue;
            float push = Math.Max(u,v);
            if (push >= best) continue;
            best = push;
            normal = face.N;
            startDepth = u;
            endDepth = v;
        }
        if (entry >= exit || best == float.MaxValue) return false;
        if (prior != default)
        {
            // Search this same solid only. Bound the alternative so a tight
            // gap cannot eject the entire line through a distant side wall.
            float limit = best+Math.Max(.5f,(x-y).Length());
            var local = Vector3.Transform(prior,inverse);
            foreach (ref readonly var face in s.Faces.AsSpan())
            {
                if (Vector3.Dot(face.N,local) < -.05f) continue;
                float depth = face.D*s.Scale+skin;
                float u = depth-Vector3.Dot(x,face.N);
                float v = depth-Vector3.Dot(y,face.N);
                if ((pinned == 1 && u > 0) || (pinned == 2 && v > 0)) continue;
                float push = Math.Max(u,v);
                if (push >= limit) continue;
                limit = best = push;
                normal = face.N;
                startDepth = u;
                endDepth = v;
            }
        }
        if (pinned == 3)
        {
            // Detour over a side of the solid, never back along the chord.
            var direction = y-x;
            float len2 = direction.LengthSquared();
            if (len2 < 1e-10f) return false;
            var center = x+direction*((entry+exit)*.5f);
            best = float.MaxValue;
            foreach (ref readonly var f in s.Faces.AsSpan())
            {
                float along = Vector3.Dot(direction,f.N);
                float across = 1-along*along/len2;
                if (across < .03f) continue;
                float cost = (f.D*s.Scale + skin - Vector3.Dot(center,f.N)
                    + .5f*Math.Abs(along)*(exit-entry))/across;
                if (cost >= best) continue;
                normal = f.N-direction*(along/len2);
                best = cost;
            }
            if (best == float.MaxValue) return false;
        }
        hit = new Hit { Enter = entry, Exit = exit, Normal = Vector3.Transform(normal,s.Rotation), Depth = best, StartDepth = startDepth, EndDepth = endDepth };
        return true;
    }
}
