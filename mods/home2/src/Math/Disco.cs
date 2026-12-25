using System;

namespace MeowSci.Home2.Core;

/// <summary>How a searchlight wanders in the disco.</summary>
internal enum DiscoPattern { Circle, Eight, Sweep, Rose, Wander }

/// <summary>What the disco is set to.</summary>
/// <param name="Lamps">How many searchlights take part, spread evenly along the drum.</param>
/// <param name="Speed">Over how fast each would move by itself.</param>
/// <param name="SwingDeg">How far from straight out a beam goes at most.</param>
/// <param name="BlendSeconds">From one colour to the next, on average.</param>
/// <param name="Seed">Another number is another show.</param>
internal sealed record DiscoSettings(int Lamps, double Speed, double SwingDeg, double BlendSeconds, int Seed)
{
    public const double LeastSpeed = 0.1, MostSpeed = 4.0, LeastSwingDeg = 10.0, MostSwingDeg = 75.0, LeastBlendSeconds = 0.5, MostBlendSeconds = 20.0;

    public static DiscoSettings Default => new(26, 1.0, 55.0, 3.0, 1);

    /// <summary>With every value in its limits.</summary>
    public DiscoSettings Within(int heads) => this with
    {
        Lamps = Math.Clamp(Lamps, 1, heads),
        Speed = Math.Clamp(Speed, LeastSpeed, MostSpeed),
        SwingDeg = Math.Clamp(SwingDeg, LeastSwingDeg, MostSwingDeg),
        BlendSeconds = Math.Clamp(BlendSeconds, LeastBlendSeconds, MostBlendSeconds),
    };

    /// <summary>Whether a head takes part.</summary>
    public bool Has(int head, int heads) => (head + 1) * Lamps / heads != head * Lamps / heads;
}

/// <summary>A colour in linear light, each part 0 to 1.</summary>
internal readonly record struct Rgb(double R, double G, double B)
{
    /// <summary>A full colour of a hue, 0 to 1 round the circle; dark ones like blue are helped with a little white.</summary>
    public static Rgb OfHue(double hue)
    {
        double Part(double shift) => Math.Clamp(Math.Abs((hue + shift) % 1.0 * 6.0 - 3.0) - 1.0, 0.0, 1.0);
        double r = Part(0.0), g = Part(2.0 / 3.0), b = Part(1.0 / 3.0), light = 0.21 * r + 0.72 * g + 0.07 * b, white = 0.12 * (1.0 - light);
        return new Rgb(Math.Min(r + white, 1.0), Math.Min(g + white, 1.0), Math.Min(b + white, 1.0));
    }
}

/// <summary>
/// One searchlight's part in the disco. All that sets it apart from the others, its pattern, rates, width, where it starts and its colours, is
/// drawn from the seed and its number, so a show can be had again.
/// </summary>
internal sealed class DiscoLamp
{
    private readonly uint _key;
    private readonly DiscoPattern _pattern;
    private readonly double _rate, _start, _turn, _width, _ratio, _colourRate, _colourStart, _hue;

    public DiscoLamp(int seed, int head)
    {
        _key = Mix((uint)seed * 0x9E3779B9u ^ Mix((uint)head + 0x51ED270Bu));
        _pattern = (DiscoPattern)(int)(Draw(0) * 5.0);
        // One round in 6 to 20 seconds, either way.
        _rate = 2.0 * Math.PI / (6.0 + 14.0 * Draw(1)) * (Draw(2) < 0.5 ? -1.0 : 1.0);
        _start = 1000.0 * Draw(3);
        _turn = 2.0 * Math.PI * Draw(4);
        _width = 0.55 + 0.45 * Draw(5);
        _ratio = 0.35 + 0.5 * Draw(6);
        _colourRate = 0.75 + 0.5 * Draw(7);
        _colourStart = 1000.0 * Draw(8);
        _hue = Draw(9);
    }

    public DiscoPattern Pattern => _pattern;

    /// <summary>Where it looks, as two parts of its swing: along the drum and round it. Never further than 1 from the middle.</summary>
    /// <param name="clock">Seconds of the show, times its speed.</param>
    public (double Along, double Round) Look(double clock)
    {
        double t = _rate * (clock + _start);
        (double x, double y) = _pattern switch
        {
            DiscoPattern.Circle => (Math.Cos(t), Math.Sin(t)),
            DiscoPattern.Eight => (Math.Sin(t), 0.5 * Math.Sin(2.0 * t)),
            // To and fro, on a line that slowly turns.
            DiscoPattern.Sweep => (Math.Sin(1.6 * t) * Math.Cos(0.13 * t), Math.Sin(1.6 * t) * Math.Sin(0.13 * t)),
            DiscoPattern.Rose => (Math.Cos(1.5 * t) * Math.Cos(_ratio * t), Math.Cos(1.5 * t) * Math.Sin(_ratio * t)),
            // Rates with no common measure: it comes to no place twice in the same way.
            _ => (0.62 * Math.Sin(t) + 0.38 * Math.Sin(1.0 + Math.Sqrt(5.0) * _ratio * t), 0.62 * Math.Cos(Math.Sqrt(2.0) * _ratio * t) + 0.38 * Math.Sin(2.0 + Math.Sqrt(3.0) * t)),
        };
        double far = Math.Sqrt(x * x + y * y), most = far > 1.0 ? _width / far : _width;
        (double sin, double cos) = Math.SinCos(_turn);
        return (most * (x * cos - y * sin), most * (x * sin + y * cos));
    }

    /// <summary>The same as a direction in the drum's frame.</summary>
    public Vec3 Ahead(in SpotlightHead head, double clock, double swingDeg)
    {
        (double along, double round) = Look(clock);
        double far = Math.Sqrt(along * along + round * round);
        if (far < 1e-9) return head.Outward;
        (double sin, double cos) = Math.SinCos(far * swingDeg * Math.PI / 180.0);
        var axis = new Vec3(1, 0, 0);
        return cos * head.Outward + (sin * along / far) * axis + (sin * round / far) * Vec3.Cross(axis, head.Outward);
    }

    /// <param name="blends">How many colours the show has gone through, on average, with the part of the next.</param>
    public Rgb Colour(double blends)
    {
        // By way of the hues between, not by mixing: half way between two opposite colours would be grey.
        double at = _colourRate * blends + _colourStart, whole = Math.Floor(at), share = at - whole, from = HueOf((long)whole);
        double hue = from + share * share * (3.0 - 2.0 * share) * (HueOf((long)whole + 1) - from);
        return Rgb.OfHue(hue - Math.Floor(hue));
    }

    /// <summary>Two hues in turn, by chance and slowly on round the circle; from one to the next it is a fifth to a half of the circle.</summary>
    private double HueOf(long index) => _hue + 0.38 * (index & 1) + 0.07 * (index >> 1) + 0.16 * (Draw(100u + (uint)index) - 0.5);

    /// <summary>A number from 0 to 1 that depends on nothing but the seed, the lamp and <paramref name="which"/>.</summary>
    private double Draw(uint which) => Mix(_key ^ Mix(which + 0x2545F491u)) / 4294967296.0;

    private static uint Mix(uint n)
    {
        n = (n ^ n >> 16) * 0x45D9F3Bu;
        n = (n ^ n >> 16) * 0x45D9F3Bu;
        return n ^ n >> 16;
    }
}
