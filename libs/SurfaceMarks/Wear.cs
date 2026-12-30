using System.Numerics;

namespace MeowSci.SurfaceMarks;

// Four packed words, 8 x 8 samples at two bits each. The GPU interpolates the surviving
// contrast. Each new plant changes the older soles it touches, never the surrounding ground.
public delegate ReadOnlySpan<uint> MaskLookup(int tile);

public struct Wear
{
    public uint A, B, C, D;

    public void Press(in Print older, in Print fresh, Vector3 offset, MaskLookup masks)
    {
        // Consecutive furrows already crossfade. Do not wear a notch into
        // the outgoing piece. Crossings and later passes still erode normally.
        if (older.Chain && fresh.Chain && ContactTrail.Profile(older.Tile) == ContactTrail.Profile(fresh.Tile)
            && ((older.Tile ^ fresh.Tile) & 1) != 0
            && Vector3.Dot(older.Forward,fresh.Forward) > .86f)
        {
            Vector3 join = older.Forward*((older.Size.Y-ContactTrail.Overlap)*.5f)
                         + fresh.Forward*((fresh.Size.Y-ContactTrail.Overlap)*.5f);
            if ((offset-join).LengthSquared() < .04f*.04f) return;
        }
        Vector3 right = Vector3.Cross(older.Forward, older.Normal) * Math.Sign(older.AtlasTile);
        Vector3 newRight = Vector3.Cross(fresh.Forward, fresh.Normal) * Math.Sign(fresh.AtlasTile);
        ReadOnlySpan<uint> mask = masks(Math.Abs(fresh.Tile));
        Vector2 span = older.Size * .75f, contact = fresh.Size * .75f;
        float invX = 8/contact.X, invY = 12/contact.Y;
        Span<uint> words = [A,B,C,D];
        for (int y = 0; y < 8; y++)
        {
            Vector3 row = older.Forward * ((3.5f-y)*(span.Y/8)) - offset;
            for (int x = 0; x < 8; x++)
            {
                Vector3 delta = row + right * ((x-3.5f)*(span.X/8));
                int u = (int)MathF.Floor(4 + Vector3.Dot(delta,newRight)*invX);
                int v = (int)MathF.Floor(6 - Vector3.Dot(delta,fresh.Forward)*invY);
                if ((uint)u >= 8 || (uint)v >= 12) continue;
                uint coverage = (mask[v] >> (4*u)) & 15;
                if (coverage < 4) continue;
                int shift = (y%2*8+x)*2;
                ref uint word = ref words[y/2];
                uint old = (word >> shift) & 3;
                uint next = Math.Min(3u, old + (coverage >= 10 ? 2u : 1u));
                word += (next-old) << shift;
            }
        }
        A = words[0]; B = words[1]; C = words[2]; D = words[3];
    }
}

// A cell is twice the search radius, so eight buckets suffice even on a cell corner.
// Newest-first chains use insertion numbers. An expired link terminates the whole chain,
// including when a ring slot is reused. All storage is allocated with the trail.
internal sealed class Overlaps(int capacity, MaskLookup masks)
{
    private readonly long[] _heads = new long[capacity], _links = new long[capacity];
    private readonly Wear[] _wear = new Wear[capacity];
    public readonly DirtySlots Changes = new(capacity);
    private long _serial;

    public ref readonly Wear At(int slot) => ref _wear[slot];

    private int Hash(int x, int y, int z) =>
        (int)((uint)((x*73856093) ^ (y*19349663) ^ (z*83492791)) % (uint)capacity);

    public void Add(Print[] prints, int slot, in Print fresh)
    {
        // Vehicle marks reach 1.53 m per side. Retain the tight boot-only
        // rejection before doing the 64 mask samples for an actual overlap.
        const double radius = 1.66, width = 2*radius;
        Point p = fresh.Centre;
        int x = (int)Math.Floor((p.X-radius)/width);
        int y = (int)Math.Floor((p.Y-radius)/width);
        int z = (int)Math.Floor((p.Z-radius)/width);
        Span<int> visited = stackalloc int[8];
        int count = 0;
        for (int corner = 0; corner < 8; corner++)
        {
            int hash = Hash(x+(corner&1), y+((corner>>1)&1), z+(corner>>2));
            if (visited[..count].Contains(hash)) continue;
            visited[count++] = hash;
            for (long n = _heads[hash]; n > 0 && n > _serial+1-capacity;)
            {
                int index = (int)((n-1)%capacity);
                ref readonly Print old = ref prints[index];
                Vector3 delta = p.RelativeTo(old.Centre);
                float reach = (old.Scuff || fresh.Scuff) ? (old.Size.Length()+fresh.Size.Length())*.38f : .32f;
                if (delta.LengthSquared() < reach*reach && old.Body == fresh.Body
                    && MathF.Abs(Vector3.Dot(delta,old.Normal)) < .08f)
                {
                    Wear before = _wear[index];
                    _wear[index].Press(old, fresh, delta, masks);
                    ref readonly Wear after = ref _wear[index];
                    if (before.A != after.A || before.B != after.B || before.C != after.C || before.D != after.D)
                        Changes.Mark(index);
                }
                n = _links[index];
            }
        }
        int bucket = Hash((int)Math.Floor(p.X/width), (int)Math.Floor(p.Y/width), (int)Math.Floor(p.Z/width));
        _links[slot] = _heads[bucket];
        _heads[bucket] = ++_serial;
        _wear[slot] = default;
        Changes.Mark(slot);
    }

    public void Clear()
    {
        _serial = 0;
        Changes.Clear();
        Array.Clear(_heads);
    }
}
