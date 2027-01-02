using System.Numerics;
using Brutal.Numerics;
using KSA;

namespace OutOfOptions.Lifeline;

// Shared only on the main thread. Relative coordinates are metres from the
// destination rail in nonrotating axes. An owner of -1 means a passing vessel.
internal sealed class Contacts
{
    internal const float Skin = .021f;
    private readonly record struct Frame(HullIndex Hull, Vector3 Origin, Quaternion Inverse, Part? Ignore, int Owner,
        float3 Drift, float3 Spin, Vehicle? SightOwner);
    private Frame[] frames = new Frame[4];
    private HullIndex.Packet[] packets = new HullIndex.Packet[4*HullIndex.Packets];
    private int count;
    internal static readonly Contacts Scene = new();

    internal void Reset()
    {
        Array.Clear(frames,0,count);
        count = 0;
    }

    internal void Include(HullIndex hull, Vector3 origin, Quaternion inverse, Part? ignore, int owner,
        float3 drift = default, float3 spin = default, Vehicle? sightOwner = null)
    {
        if (count == frames.Length) Array.Resize(ref frames,count*2);
        frames[count++] = new(hull,origin,inverse,ignore,owner,drift,spin,sightOwner);
    }

    internal void Gather(Source source, Anchor target, double3 origin, float reach, double3 glide = default)
    {
        Reset();
        var ship = target.Ship;
        // Relative surface displacement in one fixed sleeve tick. Cancel
        // common orbital velocity before narrowing to single precision.
        var spin = ship.BodyRates.Transform(ship.Body2Cce);
        var radius = (origin-ship.CenterOfMassAsmb).Transform(ship.Body2Cce);
        var center = ship.GetPositionEcl()+radius;
        var velocity = ship.GetVelocityEcl()+double3.Cross(spin,radius)+glide;
        Include(HullIndex.For(ship),origin.ToBepu(),ship.Body2Cce.Inverse().ToBepu(),target.Rail,0,
            float3.Pack(-glide*Cable.H),float3.Pack(spin*Cable.H));
        Add(source.Ship,1,source.Rail);
        foreach (var other in ship.NearbyVehicles)
        {
            if (other == source.Ship || other == ship || other is KittenEva || other.IsDisposed) continue;
            if ((center-other.GetPositionEcl()).Length() > reach + other.BoundingSphereRadiusBody + 1) continue;
            Add(other,-1,null);
        }

        void Add(Vehicle v, int owner, Part? ignore)
        {
            var q = v.Body2Cce.Inverse();
            var offset = center-v.GetPositionEcl();
            var p = offset.Transform(q) + v.CenterOfMassAsmb;
            var omega = v.BodyRates.Transform(v.Body2Cce);
            var drift = v.GetVelocityEcl()-velocity+double3.Cross(omega,offset);
            Include(HullIndex.For(v),p.ToBepu(),q.ToBepu(),ignore,owner,
                float3.Pack(drift*Cable.H),float3.Pack(omega*Cable.H));
        }
    }

    internal bool Cast(float3 a, float3 b, float skin, out HullIndex.Hit hit, int pinned = 0, Vector3 prior = default)
    {
        for (int i = 0; i < count; i++)
        {
            ref readonly var f = ref frames[i];
            var x = Vector3.Transform(a.ToBepu(),f.Inverse)+f.Origin;
            var y = Vector3.Transform(b.ToBepu(),f.Inverse)+f.Origin;
            if (!f.Hull.Cast(x,y,skin,f.Ignore,out hit,pinned,
                prior == default ? default : Vector3.Transform(prior,f.Inverse))) continue;
            hit.Owner = f.Owner;
            hit.FrameIndex = i;
            hit.Normal = Vector3.Transform(hit.Normal,Quaternion.Conjugate(f.Inverse));
            return true;
        }
        hit = default;
        return false;
    }

    private double3 eye;
    internal void PrepareSight(Source source)
    {
        Reset();
        var ship = source.Ship;
        var local = source.Rail == null ? new double3(0,0,-.7) : source.Point;
        eye = ship.GetPositionEcl() + (local-ship.CenterOfMassAsmb).Transform(ship.Body2Cce);
        if (source.Rail != null)
            Include(HullIndex.For(ship),local.ToBepu(),ship.Body2Cce.Inverse().ToBepu(),source.Rail,1);
        foreach (var v in ship.NearbyVehicles)
        {
            if (v == ship || (v is KittenEva && !source.IsSpool) || v.IsDisposed) continue;
            var delta = eye-v.GetPositionEcl();
            if (delta.Length() > Lifelines.SearchRadius + v.BoundingSphereRadiusBody) continue;
            var q = v.Body2Cce.Inverse();
            Include(HullIndex.For(v),(delta.Transform(q)+v.CenterOfMassAsmb).ToBepu(),q.ToBepu(),null,0,sightOwner:v);
        }
    }

    internal bool Visible(Anchor anchor)
    {
        var v = anchor.Ship;
        var travel = (v.GetPositionEcl()-eye+(anchor.Point-v.CenterOfMassAsmb).Transform(v.Body2Cce)).ToBepu();
        for (int i = 0; i < count; i++)
        {
            ref readonly var f = ref frames[i];
            if (v is KittenEva && f.SightOwner == v) continue;
            var end = f.Origin+Vector3.Transform(travel,f.Inverse);
            if (f.Hull.Cast(f.Origin,end,0,f.Ignore ?? anchor.Rail,out _)) return false;
        }
        return true;
    }

    internal int Project(Span<float3> p, Span<float3> previous)
    {
        int possible = Candidates(p);
        if (possible == 0) return 0;
        return Resolve(possible,p,previous);
    }

    private int Candidates(ReadOnlySpan<float3> p)
    {
        Span<Vector3> chain = stackalloc Vector3[Cable.N+1];
        int possible = 0;
        if (packets.Length < count*HullIndex.Packets) Array.Resize(ref packets,frames.Length*HullIndex.Packets);
        for (int i = 0; i < count; i++)
        {
            ref readonly var f = ref frames[i];
            for (int j = 0; j <= Cable.N; j++)
                chain[j] = Vector3.Transform(p[j].ToBepu(),f.Inverse)+f.Origin;
            possible |= f.Hull.Candidates(chain,f.Ignore,packets.AsSpan(i*HullIndex.Packets,HullIndex.Packets));
        }
        return possible;
    }

    // Inelastic normal response and Coulomb-limited slip in the hull frame.
    // Verlet velocities are displacements per tick. A small pressure term
    // covers resting contact without treating deep overlap as an impact.
    internal static float3 Friction(float3 relative, float3 normal, float depth)
    {
        const float grip = .45f, sliding = .32f;
        float vn = float3.Dot(relative,normal);
        if (vn > 0) return relative;
        var tangent = relative-normal*vn;
        float load = Math.Max(-vn,Math.Min(depth,.002f));
        float limit = grip*load;
        float speed2 = tangent.LengthSquared();
        if (speed2 <= limit*limit) return default;
        return tangent*(1-sliding*load/MathF.Sqrt(speed2));
    }

    private bool Contact(int edge, float3 a, float3 b, int pin, out HullIndex.Hit hit)
    {
        for (int i = 0; i < count; ++i)
        {
            ref readonly var f = ref frames[i];
            ref readonly var packet = ref packets[i*HullIndex.Packets+edge/HullIndex.Width];
            var x = Vector3.Transform(a.ToBepu(),f.Inverse)+f.Origin;
            var y = Vector3.Transform(b.ToBepu(),f.Inverse)+f.Origin;
            if (!f.Hull.CastPacket(in packet,x,y,f.Ignore,pin,out hit)) continue;
            hit.FrameIndex = i;
            hit.Normal = Vector3.Transform(hit.Normal,Quaternion.Conjugate(f.Inverse));
            return true;
        }
        hit = default;
        return false;
    }

    private int Resolve(int possible, Span<float3> p, Span<float3> previous)
    {
        Span<Vector3> prior = stackalloc Vector3[Cable.N+1];
        prior.Clear();
        int hits = 0;
        for (int pass = 0; possible != 0 && pass < 4; pass++)
        {
            int dirty = 0;
            while (possible != 0)
            {
                int i = BitOperations.TrailingZeroCount(possible);
                possible &= possible-1;
                int pin = i == 0 ? 1 : i == Cable.N-1 ? 2 : 0;
                if (!Contact(i,p[i],p[i+1],pin,out var hit)) continue;
                // A seam can alternate between opposing minimum translations.
                // Prefer a face that doesn't undo the preceding push.
                Vector3 last = prior[i]+prior[i+1];
                if (Vector3.Dot(last,hit.Normal) < -.05f &&
                    Cast(p[i],p[i+1],Skin,out var alternative,pin,last))
                    hit = alternative;
                ++hits;
                var normal = Float3Ex.FromBepu(hit.Normal);
                dirty |= 1 << i;
                for (int j = i; j <= i+1; j++)
                {
                    if (j == 0 || j == Cable.N) continue;
                    float depth = j == i ? hit.StartDepth : hit.EndDepth;
                    if (depth <= 0) continue;
                    ref readonly var frame = ref frames[hit.FrameIndex];
                    var surface = frame.Drift+float3.Cross(frame.Spin,p[j]);
                    var relative = p[j]-previous[j]-surface;
                    p[j] += normal*(depth+.002f);
                    previous[j] = p[j] - (surface+Friction(relative,normal,depth));
                    prior[j] = hit.Normal;
                    if (j == i) dirty |= 1 << (i-1);
                    else possible |= 1 << (i+1);
                }
            }
            possible = dirty;
        }
        return hits;
    }
}

// String-pull the shortest unobstructed spans separately from the slack
// sleeve. Budget is constant even when an anchor sits inside another part.
internal sealed class Route
{
    private const int Max = 12;
    internal readonly float3[] Points = new float3[Max];
    private readonly int[] owner = new int[Max];
    internal int Count;
    internal float Distance, Wrapped;
    internal float3 StartPin, EndPin;
    internal bool Blocked;

    internal void Trace(Contacts contacts, float3 end)
    {
        Points[0] = default;
        Points[1] = end;
        Count = 2;
        StartPin = EndPin = default;
        Wrapped = 0;
        Distance = end.Length();
        Blocked = false;
        if (!contacts.Cast(default,end,Contacts.Skin,out var hit,3)) return;
        int i = 0;
        while (i < Count-1)
        {
            var a = Points[i];
            var b = Points[i+1];
            if (Count > Max-2 || hit.Depth > 10 || hit.Enter <= 0 || hit.Exit >= 1)
            { Blocked = true; break; }
            var lift = Float3Ex.FromBepu(hit.Normal)*(hit.Depth+.035f);
            var left = a+(b-a)*hit.Enter + lift;
            var right = a+(b-a)*hit.Exit + lift;
            int extra = (right-left).Length() > .015f ? 2 : 1;
            Array.Copy(Points,i+1,Points,i+1+extra,Count-1-i);
            Array.Copy(owner,i+1,owner,i+1+extra,Count-1-i);
            Count += extra;
            Points[i+extra] = right;
            Points[i+1] = left;
            owner[i+1] = owner[i+extra] = hit.Owner;
            while (i < Count-1 && !contacts.Cast(Points[i],Points[i+1],Contacts.Skin,out hit,3)) i++;
        }
        if (Blocked) { Count = 2; Points[1] = end; return; }

        // Remove redundant knots. Never debit the freely moving slack loops.
        int last = Count-1, next = 0;
        Distance = 0;
        for (int j = 0; j < last;)
        {
            // The initial cast already proved the original chord obstructed.
            int k = j == 0 ? last-1 : last;
            while (k > j+1 && contacts.Cast(Points[j],Points[k],Contacts.Skin,out _)) k--;
            Distance += (Points[k]-Points[j]).Length();
            Points[++next] = Points[k];
            owner[next] = owner[k];
            j = k;
        }
        Count = next+1;
        int l = 0, r = next;
        while (l+1 < r && owner[l+1] == 0) l++;
        while (r-1 > l && owner[r-1] == 1) r--;
        StartPin = Points[l];
        EndPin = Points[r]-end;
        Wrapped = Math.Max(0,Distance-(Points[r]-Points[l]).Length());
    }

    internal void Lay(Span<float3> nodes)
    {
        // Reserve one sample at every corner so interpolation never takes a
        // chord straight through a narrow obstacle.
        int start = 0;
        float length = 0;
        nodes[0] = default;
        for (int i = 1; i < Count; ++i)
        {
            var d = Points[i]-Points[i-1];
            length += d.Length();
            int stop = i == Count-1 ? nodes.Length-1 :
                Math.Clamp((int)MathF.Round(length*(nodes.Length-1)/Distance),start+1,nodes.Length-(Count-i));
            for (int j = start+1; j <= stop; ++j)
                nodes[j] = Points[i-1] + d*((float)(j-start)/(stop-start));
            start = stop;
        }
    }
}
