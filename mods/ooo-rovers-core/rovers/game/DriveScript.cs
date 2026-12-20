using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One leg of a scripted drive: a command held for a time or until a distance is driven, whichever ends first.</summary>
internal readonly record struct DriveLeg(DriveCommand Command, double Seconds, double Metres);

/// <summary>
/// A test drive as a list of legs (docs/game-tests.md, "Rover commands"), told the time and the distance driven since it
/// began; game free so it is checked headless. Main thread only.
/// </summary>
internal sealed class DriveScript(IReadOnlyList<DriveLeg> legs)
{
    private int _leg;
    private double _legStartTime, _legStartDistance;

    public IReadOnlyList<DriveLeg> Legs => legs;

    /// <summary>The leg now driven, or -1 once all are done.</summary>
    public int Leg => _leg < legs.Count ? _leg : -1;

    public bool Done => _leg >= legs.Count;

    /// <summary>Moves on past every leg that has ended by now; the command to drive, or null when the script is done.</summary>
    public DriveCommand? Advance(double time, double distance)
    {
        while (_leg < legs.Count)
        {
            DriveLeg leg = legs[_leg];
            bool timeUp = leg.Seconds > 0 && time - _legStartTime >= leg.Seconds;
            bool farEnough = leg.Metres > 0 && distance - _legStartDistance >= leg.Metres;
            if (!timeUp && !farEnough) return leg.Command;
            _leg++;
            _legStartTime = time;
            _legStartDistance = distance;
        }
        return null;
    }
}
