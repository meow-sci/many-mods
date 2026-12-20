namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Reserve most of reset slider travel for small, precise movements.</summary>
internal static class ResetRange
{
    internal const float FineLimit = 5f;
    internal const float FineTravel = .7f;
    internal const float Maximum = 50f;

    internal static float MetresAt(float position, float minimum)
    {
        position = Math.Clamp(position, 0f, 1f);
        float distance = position <= FineTravel
            ? minimum + (FineLimit - minimum) * position / FineTravel
            : FineLimit + (Maximum - FineLimit) * (position - FineTravel) / (1f - FineTravel);
        return MathF.Round(distance, 1, MidpointRounding.AwayFromZero);
    }

    internal static float PositionAt(float metres, float minimum)
    {
        metres = Math.Clamp(metres, minimum, Maximum);
        return metres <= FineLimit
            ? FineTravel * (metres - minimum) / (FineLimit - minimum)
            : FineTravel + (1f - FineTravel) * (metres - FineLimit) / (Maximum - FineLimit);
    }
}
