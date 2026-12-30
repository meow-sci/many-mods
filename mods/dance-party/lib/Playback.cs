namespace MeowSci.DancePartyLib;

internal sealed class Playback(float duration, bool loop = true)
{
    public float Phase { get; private set; }
    public int Loops { get; private set; }
    public bool Finished => !loop && Phase >= duration;

    public void Advance(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0) return;
        float next = Phase + dt;
        if (!loop)
        {
            Phase = Math.Min(next, duration);
            return;
        }
        Loops += (int)(next / duration);
        Phase = next % duration;
    }
}
