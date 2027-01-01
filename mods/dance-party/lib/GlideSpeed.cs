namespace MeowSci.DancePartyLib;

/// <summary>Match four 14.8 cm slides to the clip despite different surface friction.</summary>
public sealed class GlideSpeed(float duration)
{
    private readonly float _pace = 4 * .148f / duration;
    private float _correction;

    public float Update(float groundSpeed, float dt)
    {
        // Close the speed error over roughly a quarter step. Bound the command
        // so hitting a wall can't build up a burst of speed on release.
        float gain = Math.Clamp(dt / .15f, 0, 1);
        _correction = Math.Clamp(_correction + (_pace - groundSpeed) * gain, -_pace, _pace);
        return _pace + _correction;
    }
}
