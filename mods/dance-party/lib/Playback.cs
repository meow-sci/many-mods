namespace MeowSci.DancePartyLib;

internal sealed class Playback(float duration, bool loop = true, int playCount = 1)
{
    public float Phase { get; private set; }
    public int Loops { get; private set; }
    public bool Finished => !loop && Phase >= duration;

    public void Advance(float dt)
    {
        if (Finished || !float.IsFinite(dt) || dt <= 0) return;
        float next = Phase + dt;
        // Count wraps between passes. Keep the final pose until the player detaches.
        if (!loop && next >= duration * (playCount - Loops))
        {
            Loops = playCount - 1;
            Phase = duration;
            return;
        }
        Loops += (int)(next / duration);
        Phase = next % duration;
    }
}
