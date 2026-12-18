using System.Numerics;

namespace MeowSci.PreGame.Contracts;

public enum CameraGroup { Rover, Site }

public readonly record struct CameraRect(Vector2 Position, Vector2 Size)
{
    public Vector2 End => Position + Size;

    public float Overlap(CameraRect other)
    {
        Vector2 extent = Vector2.Max(Vector2.Zero, Vector2.Min(End, other.End) - Vector2.Max(Position, other.Position));
        return extent.X * extent.Y;
    }
}

public readonly record struct CameraPlacement(CameraRect Bounds, bool Resize);

/// <summary>Coordinates the positions of our own open camera windows. All callers use screen coordinates on the main thread.</summary>
public sealed class CameraLayout
{
    private sealed class Entry(object owner, CameraGroup group)
    {
        public readonly object Owner = owner;
        public readonly CameraGroup Group = group;
        public CameraRect Bounds;
        public Vector2 DefaultSize;
        public CameraPlacement? Pending;
    }

    private readonly List<Entry> _entries = [];
    private readonly CameraRect?[] _obstacles = new CameraRect?[2];

    public int Count => _entries.Count;

    public int OverlappingPairs
    {
        get
        {
            int overlaps = 0;
            for (int i = 0; i < _entries.Count; i++)
                for (int j = i + 1; j < _entries.Count; j++)
                    if (_entries[i].Bounds.Overlap(_entries[j].Bounds) > 1) overlaps++;
            return overlaps;
        }
    }

    public void Avoid(CameraGroup group, CameraRect? bounds) => _obstacles[(int)group] = bounds;

    /// <summary>Returns a placement once for a new window, or after an explicit arrange or reset.</summary>
    public CameraPlacement? Prepare(object owner, CameraGroup group, Vector2 defaultSize, CameraRect work, float gap)
    {
        Entry? entry = Find(owner);
        if (entry == null)
        {
            entry = new Entry(owner, group) { DefaultSize = defaultSize };
            var occupied = Occupied();
            int ordinal = _entries.Count(e => e.Group == group);
            entry.Bounds = Choose(group, ordinal, defaultSize, work, gap, occupied, occupied.Count - Count);
            entry.Pending = new CameraPlacement(entry.Bounds, true);
            _entries.Add(entry);
        }
        entry.DefaultSize = defaultSize;
        return entry.Pending;
    }

    /// <summary>Manual moves and resizes are authoritative until the player asks to arrange or reset.</summary>
    public void Observe(object owner, CameraRect actual)
    {
        if (Find(owner) is not { } entry) return;
        entry.Bounds = actual;
        entry.Pending = null;
    }

    public void Release(object owner)
    {
        if (Find(owner) is { } entry) _entries.Remove(entry);
    }

    /// <summary>Lay out all open cameras. Reset additionally returns each camera to its normal opening size.</summary>
    public void Arrange(CameraRect work, float gap, bool reset)
    {
        var occupied = new List<CameraRect>(Count + 2);
        AddObstacles(occupied);
        int obstacles = occupied.Count;
        // Larger windows have fewer places to fit. Reset preserves opening order and familiar default positions.
        IEnumerable<Entry> arranged = reset ? _entries : _entries.OrderByDescending(e => e.Bounds.Size.X * e.Bounds.Size.Y);
        Span<int> groupOrdinals = stackalloc int[2];
        groupOrdinals.Clear();
        foreach (Entry entry in arranged)
        {
            Vector2 size = reset ? entry.DefaultSize : entry.Bounds.Size;
            entry.Bounds = Choose(entry.Group, groupOrdinals[(int)entry.Group]++, size, work, gap, occupied, obstacles);
            entry.Pending = new CameraPlacement(entry.Bounds, reset || entry.Bounds.Size != size);
            occupied.Add(entry.Bounds);
        }
    }

    private Entry? Find(object owner)
    {
        foreach (Entry entry in _entries)
            if (ReferenceEquals(entry.Owner, owner)) return entry;
        return null;
    }

    private List<CameraRect> Occupied()
    {
        var occupied = new List<CameraRect>(Count + 2);
        AddObstacles(occupied);
        foreach (Entry entry in _entries) occupied.Add(entry.Bounds);
        return occupied;
    }

    private void AddObstacles(List<CameraRect> occupied)
    {
        foreach (CameraRect? obstacle in _obstacles)
            if (obstacle is { } bounds) occupied.Add(bounds);
    }

    private static CameraRect Choose(CameraGroup group, int ordinal, Vector2 size, CameraRect work, float gap,
        List<CameraRect> occupied, int obstacles)
    {
        size = Vector2.Min(size, work.Size);
        Vector2 min = work.Position, max = work.End - size;
        Vector2 preferred = group == CameraGroup.Site
            ? new Vector2(max.X - gap - (ordinal % 2) * (size.X + gap), min.Y + gap + (ordinal / 2) * (size.Y + gap))
            : new Vector2(ordinal % 2 == 0 ? min.X + gap : max.X - gap, min.Y + gap + (ordinal / 2) * (size.Y + gap));
        preferred = Vector2.Clamp(preferred, min, max);
        // A disjoint fit can be slid until it touches a work-area or occupied edge. Include those edges, plus the
        // preferred position. Keep cameras clear of each other first, then avoid the HUDs where possible.
        var xs = new List<float>(3 + 2 * occupied.Count) { min.X, max.X, preferred.X };
        var ys = new List<float>(3 + 2 * occupied.Count) { min.Y, max.Y, preferred.Y };
        foreach (CameraRect rect in occupied)
        {
            xs.Add(Math.Clamp(rect.Position.X - gap - size.X, min.X, max.X));
            xs.Add(Math.Clamp(rect.End.X + gap, min.X, max.X));
            ys.Add(Math.Clamp(rect.Position.Y - gap - size.Y, min.Y, max.Y));
            ys.Add(Math.Clamp(rect.End.Y + gap, min.Y, max.Y));
        }
        float bestOverlap = float.PositiveInfinity, bestHudOverlap = float.PositiveInfinity, bestDistance = float.PositiveInfinity;
        CameraRect best = new(preferred, size);
        foreach (float x in xs)
            foreach (float y in ys)
            {
                CameraRect candidate = new(new Vector2(x, y), size);
                float overlap = 0, hudOverlap = 0;
                for (int i = 0; i < occupied.Count; i++)
                {
                    float area = candidate.Overlap(occupied[i]);
                    if (i < obstacles) hudOverlap += area;
                    else overlap += area;
                }
                float distance = Vector2.DistanceSquared(candidate.Position, preferred);
                if (overlap > bestOverlap || overlap == bestOverlap && (hudOverlap > bestHudOverlap
                    || hudOverlap == bestHudOverlap && distance >= bestDistance)) continue;
                best = candidate;
                bestOverlap = overlap;
                bestHudOverlap = hudOverlap;
                bestDistance = distance;
            }
        return best;
    }
}
