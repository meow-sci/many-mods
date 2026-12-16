namespace MeowSci.PreGame.Complex.Drawing;

/// <summary>
/// The drawing switches (docs/complex/integration.md, "Drawing"): each feature can be turned off alone, by the player
/// later and by the harness now (<c>complex.options</c>), so pictures with and without can be compared. A feature that
/// failed is switched off here.
/// </summary>
internal static class ComplexOptions
{
    /// <summary>The site's pieces and props.</summary>
    public static bool Draw = true;

    /// <summary>The static object shader with glow and glass (otherwise the game's own).</summary>
    public static bool Shader = true;

    /// <summary>The site in the sun's shadow maps.</summary>
    public static bool Shadows = true;

    /// <summary>The site's lamps and room lights.</summary>
    public static bool Lights = true;
}
