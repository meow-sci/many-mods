using System.Numerics;

namespace MeowSci.OneSmallStepLib;

internal readonly record struct Point(double X, double Y, double Z)
{
    public Vector3 RelativeTo(Point origin) => new((float)(X-origin.X), (float)(Y-origin.Y), (float)(Z-origin.Z));
}

// A signed one-based tile encodes both handedness and the chosen impression.
internal readonly record struct Print(string Body, Point Centre, Vector3 Forward, Vector3 Normal, sbyte Tile)
{
    public bool Valid => Tile is >= -10 and <= 10 and not 0
        && Centre.RelativeTo(default).LengthSquared() is > 0 and < 1e26f
        && MathF.Abs(Forward.LengthSquared()-1) < .002f && MathF.Abs(Normal.LengthSquared()-1) < .002f
        && MathF.Abs(Vector3.Dot(Forward, Normal)) < .002f;
}

internal static class Impressions
{
    public const int DefaultFullPercent = 70;
    // Choose the class first. Excluding the previous tile within that class preserves the class weights.
    public static int Pick(Random random, int fullPercent, int previous)
    {
        int roll = random.Next(300);
        ReadOnlySpan<byte> tiles = roll < 3*fullPercent ? [1,2,8,10]
            : roll < 200+fullPercent ? [4,5,7,9] : [3,6];
        int skip = tiles.IndexOf((byte)previous);
        if (skip < 0) return tiles[random.Next(tiles.Length)];
        int i = random.Next(tiles.Length-1);
        return tiles[i >= skip ? i+1 : i];
    }
}

internal struct Foot
{
    private bool _down, _marked;
    private Point _last;

    // Hysteresis between the sole resting flat and rising into the swing.
    public bool Planted(float ankleX, float ankleZ, float toeZ, float toeReach, bool sprint)
    {
        if (ankleX < -.04f) _down = false;
        if (_down || !(ankleX > -.025f && toeReach > .035f && ankleZ >= (sprint ? -.108f : -.100f)
            && toeZ >= (sprint ? -.060f : -.050f))) return false;
        return _down = true;
    }

    public bool Moved(Point point)
    {
        if (_marked && point.RelativeTo(_last).LengthSquared() < .12f*.12f) return false;
        _last = point;
        return _marked = true;
    }
}

internal sealed class Trail
{
    public const int Max = 8192, Default = 2048;
    private Print[] _prints = [];
    private Overlaps _overlaps = new(0);
    private int _first;
    public ref readonly Wear WearAt(int i) => ref _overlaps.At((_first+i) % Limit);
    public int Limit => _prints.Length;
    public int Count { get; private set; }
    public ref readonly Print this[int i] => ref _prints[(_first+i) % Limit];

    public void Resize(int limit)
    {
        limit = Math.Clamp(limit, 0, Max);
        if (limit == Limit) return;
        var next = new Print[limit];
        int keep = Math.Min(Count, limit);
        for (int i = 0; i < keep; i++) next[i] = this[Count-keep+i];
        _overlaps = new(limit);
        for (int i = 0; i < keep; i++) _overlaps.Add(next, i, next[i]);
        _prints = next;
        Count = keep;
        _first = 0;
    }

    public void Add(in Print print)
    {
        if (Limit == 0) return;
        int slot = (_first+Count) % Limit;
        _overlaps.Add(_prints, slot, print);
        _prints[slot] = print;
        if (Count < Limit) Count++;
        else _first = (_first+1) % Limit;
    }

    public void Clear()
    {
        Array.Clear(_prints);
        _overlaps.Clear();
        _first = Count = 0;
    }
}
