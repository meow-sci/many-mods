namespace SkyFawkes.Physics;

/// <summary>
/// The glow of a vehicle that is small in the view. A glow that thins out to a pixel or two would be lost among the
/// stars, while a real entry is seen as a bright streak from very far away, so the glow is made brighter as the
/// vehicle gets smaller. It follows the size in the view alone, which changes smoothly. The drawing lifts the faint
/// parts of the glow by the boost and the bright ones hardly (<c>Lifted</c> in Glow.glsl): a craft that can still be
/// made out keeps its hue and its shape, and its head does not grow into a white disc.
/// </summary>
public static class FarLook
{
    /// <summary>The brightness grows with this power of the distance.</summary>
    public const float Rise = 0.7f;

    public const float MostBoost = 40f;

    /// <summary>Distance, in body radii, at which a body covers <paramref name="pixels"/> in a view with a field of
    /// view of 60 degrees: a zoomed-in camera counts as a near one.</summary>
    public static float Distance(float pixels, float viewHeight) => 0.866f * viewHeight / MathF.Max(pixels, 1e-3f);

    /// <summary>Body radii in one unit of the start setting. Saved settings count in these, and the default of 15
    /// stays what it was while the boost now begins where a craft is too small to tell its shape.</summary>
    public const float StartRadii = 8f;

    /// <summary>What to brighten the glow by: 1 up to the start (in body radii), rising from there on.</summary>
    public static float Boost(float distance, float start, float strength)
    {
        if (!(strength > 0f) || !(distance > 0f) || !(start > 0f)) return 1f;
        // The soft corner keeps the start from showing as the camera moves past it.
        float beyond = MathF.Pow(1f + MathF.Pow(distance / start, 4f), 0.25f);
        return MathF.Min(MathF.Pow(beyond, Rise * strength), MostBoost);
    }

    /// <summary>The boost up to which the streamers keep their length.</summary>
    public const float StretchFrom = 1.5f;

    /// <summary>How much longer the streamers run at a boost: an entry that is far away reads as a long streak. Not
    /// before the craft is a streak itself. Sync with Streamer.vert.</summary>
    public static float Stretch(float boost) => MathF.Pow(MathF.Max(boost / StretchFrom, 1f), 0.8f);

    /// <summary>Half-width in pixels of the glare round the craft at a boost, 0 for none.</summary>
    public static float Glare(float pixels, float viewHeight, float boost) =>
        boost > 1.01f ? MathF.Sqrt(pixels * pixels + 4e-6f * viewHeight * viewHeight) : 0f;

    /// <summary>1, fading to 0 just before the vehicle is too small to be given a box of gas.</summary>
    public static float Presence(float pixels, float least)
    {
        float t = Math.Clamp((pixels / least - 1.1f) / 1.4f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
