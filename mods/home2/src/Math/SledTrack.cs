using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>Where a sled is on the end face: its middle's distance from the axis and the spoke its length lies along, in the frame of its <see cref="DrumEnd"/>.</summary>
internal readonly record struct SledPose(double RadiusM, double AngleDeg);

/// <summary>A place where a sled can stand and lock into the drum.</summary>
/// <param name="Connector">Of the drum part at end A, facing out of the end; end B's has its letter after it. The hub has one for each spoke that its track can lie along, with the spoke's angle after the name.</param>
internal sealed record SledPlace(string Id, string Connector, double RadiusM, double AngleDeg)
{
    /// <summary>On the turntable, where the sled lies as the spoke that it came from.</summary>
    public bool IsHub => RadiusM == 0.0;

    public string ConnectorAt(double angleDeg, DrumEnd end)
        => Connector + end.Suffix + (IsHub ? $"{(int)Math.Round(((angleDeg % 360.0) + 360.0) % 360.0) % 360}" : "");

    public SledPose Pose => new(RadiusM, AngleDeg);
}

/// <summary>The sleds' parts, how they run and where they stand. Of <c>home2-dims.json</c>.</summary>
/// <param name="PartId">What the ids of the sleds' parts begin with. A number and the end's letter follow, as on their labels: a sled's part is its name.</param>
/// <param name="DesignId">What the names of their design files begin with.</param>
/// <param name="PerEnd">As many numbers there are at an end.</param>
/// <param name="TurnDegPerSecond">Of the turntable at the hub.</param>
/// <param name="LiftM">How far over its place a sled runs, so that it rests on nothing while it moves.</param>
internal sealed record SledSystem(string PartId, string DesignId, int PerEnd, double SpeedMps, double TurnDegPerSecond, double LiftM, SledPlace[] Places)
{
    /// <summary>The sled's name that a part's id says, "2B"; null for any other part.</summary>
    public string? NameOf(string partId)
        => partId.StartsWith(PartId, StringComparison.Ordinal) && partId[PartId.Length..] is [>= '1' and <= '9', 'A' or 'B'] name ? name : null;

    /// <summary>The names of an end's sleds in the order they are given out.</summary>
    public IEnumerable<string> NamesAt(DrumEnd end) => Enumerable.Range(1, PerEnd).Select(n => $"{n}{end.Letter}");

    public double OutermostM => Places.Max(p => p.RadiusM);

    public SledPlace Hub => Places.First(p => p.IsHub);

    /// <summary>The angle of the spoke nearest to an angle, for a sled on the turntable.</summary>
    public double NearestSpokeDeg(double angleDeg) => Places.Select(p => p.AngleDeg).Distinct().MinBy(a => Math.Abs(SledPath.Turn(a, angleDeg)));

    public SledPlace Place(string id) => Places.FirstOrDefault(p => p.Id == id)
        ?? throw new ArgumentException($"'{id}' is no place for a sled: {string.Join(", ", Places.Select(p => p.Id))}");

    /// <summary>The place nearest to a pose, and how far off it is.</summary>
    public (SledPlace Place, double AwayM) Nearest(SledPose pose)
        => Places.Select(p => (p, Away(p.Pose, pose))).MinBy(p => p.Item2);

    private static double Away(SledPose a, SledPose b)
    {
        double turn = (a.AngleDeg - b.AngleDeg) * Math.PI / 180.0;
        return Math.Sqrt(Math.Max(a.RadiusM * a.RadiusM + b.RadiusM * b.RadiusM - 2.0 * a.RadiusM * b.RadiusM * Math.Cos(turn), 0.0));
    }
}

/// <summary>A sled's way: straight along spokes, and turns only on the axis. Times are the simulation's, in seconds.</summary>
internal sealed record SledPath
{
    /// <param name="Brakes">It is at full speed at the start and only slows down.</param>
    private readonly record struct Leg(SledPose From, SledPose To, double Start, double Seconds, bool Brakes = false);

    /// <summary>To stand from any speed, s.</summary>
    private const double BrakeSeconds = 1.0;

    /// <summary>A sled this little beside its spoke's line is still on it.</summary>
    private const double SlackM = 0.3;

    private Leg[] Legs { get; init; } = [];
    public SledPose End { get; private init; }
    public double EndTime { get; private init; }

    public static SledPath Standing(SledPose at, double now = double.NegativeInfinity) => new() { End = at, EndTime = now };

    public static SledPath Plan(SledPose from, SledPose to, double now, double speed, double turnRate)
    {
        var legs = new List<Leg>();
        double time = now;
        SledPose at = from;
        double turn = Turn(at.AngleDeg, to.AngleDeg), outermost = Math.Max(at.RadiusM, to.RadiusM);
        // What a save has rounded is put right on the way out or in.
        bool turns = outermost > 0.0 ? Math.Abs(turn) * Math.PI / 180.0 * outermost > SlackM : turn != 0.0;
        if (turns && at.RadiusM > 0.0) Go(at with { RadiusM = 0.0 });
        if (turns) Go(new SledPose(0.0, at.AngleDeg + turn));
        if (at.RadiusM != to.RadiusM) Go(new SledPose(to.RadiusM, turns ? at.AngleDeg : at.AngleDeg + turn));
        return new SledPath { Legs = [.. legs], End = to, EndTime = time };

        void Go(SledPose next)
        {
            // Half a cosine: at its fastest it is pi/2 times the mean.
            double seconds = Math.Max(Math.Abs(next.RadiusM - at.RadiusM) / speed, Math.Abs(next.AngleDeg - at.AngleDeg) / turnRate) * Math.PI / 2.0;
            legs.Add(new Leg(at, next, time, seconds));
            time += seconds;
            at = next;
        }
    }

    public SledPose At(double time)
    {
        if (time >= EndTime || Legs.Length == 0) return End;
        Leg leg = Legs[0];
        foreach (Leg next in Legs)
            if (next.Start <= time) leg = next;
        double share = Math.Clamp((time - leg.Start) / leg.Seconds, 0.0, 1.0);
        double gone = leg.Brakes ? Math.Sin(Math.PI / 2.0 * share) : 0.5 - 0.5 * Math.Cos(Math.PI * share);
        return new SledPose(leg.From.RadiusM + gone * (leg.To.RadiusM - leg.From.RadiusM), leg.From.AngleDeg + gone * (leg.To.AngleDeg - leg.From.AngleDeg));
    }

    /// <summary>How fast it goes out along its spoke, m/s; under 0 it comes in.</summary>
    public double SpeedAt(double time)
    {
        const double step = 0.01;
        return (At(time + step).RadiusM - At(time - step).RadiusM) / (2.0 * step);
    }

    /// <summary>Stops on its spoke, short of where it was going.</summary>
    public SledPath Brake(double now)
    {
        SledPose at = At(now);
        double speed = SpeedAt(now), way = Math.Abs(speed) * BrakeSeconds * 2.0 / Math.PI, left = Math.Abs(End.RadiusM - at.RadiusM);
        if (Math.Min(way, left) < 1e-3) return Standing(at, now);
        SledPose end = at with { RadiusM = at.RadiusM + Math.Sign(speed) * Math.Min(way, left) };
        return new SledPath { Legs = [new Leg(at, end, now, BrakeSeconds, Brakes: true)], End = end, EndTime = now + BrakeSeconds };
    }

    /// <summary>From one angle to another the short way, -180 to 180.</summary>
    public static double Turn(double from, double to) => Math.IEEERemainder(to - from, 360.0);
}
