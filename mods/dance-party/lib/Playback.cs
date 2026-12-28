namespace MeowSci.DancePartyLib;

internal sealed class Playback(float duration)
{
    public float Phase { get; private set; }
    public int Loops { get; private set; }

    public void Advance(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0) return;
        float next = Phase + dt;
        Loops += (int)(next / duration);
        Phase = next % duration;
    }
}
