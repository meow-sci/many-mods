namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>
/// The system's switches (docs/complex/integration.md, "Drawing"): each feature can be turned off alone, by the player
/// later and by the harness now (<c>complex.options</c>), so pictures with and without can be compared. A feature that
/// failed is switched off here.
/// </summary>
internal static class ComplexOptions
{
    /// <summary>
    /// The whole complex. Off: <c>LaunchComplexSystem.TryGetSite</c> answers as on a world without a site, so nothing is
    /// drawn, solid, lit or offered, the editor has the game's room, and carts nobody uses are taken away.
    /// </summary>
    public static bool Site = true;

    /// <summary>The site's pieces and props.</summary>
    public static bool Draw = true;

    /// <summary>The static object shader with glow and glass (otherwise the game's own).</summary>
    public static bool Shader = true;

    /// <summary>The site in the sun's shadow maps.</summary>
    public static bool Shadows = true;

    /// <summary>The site's lamps and room lights.</summary>
    public static bool Lights = true;

    /// <summary>Local preference for the launch pad's transient flame-trench plume and smoke.</summary>
    public static bool TrenchSmoke
    {
        get => Ui.ComplexHud.Placement.TrenchSmokeEnabled;
        set
        {
            if (Ui.ComplexHud.Placement.TrenchSmokeEnabled == value) return;
            Ui.ComplexHud.Placement.TrenchSmokeEnabled = value;
            if (!value) Drawing.TrenchSmoke.Reset();
            Ui.ComplexHud.SavePlacement();
        }
    }

    /// <summary>Overall gain of the outdoor lamps and floods (night and always lights), live.</summary>
    public static float OutdoorGain = 0.6f;

    /// <summary>Overall gain of the room lights, live.</summary>
    public static float IndoorGain = 0.8f;

    /// <summary>The site's colliders in the physics (Physics/SitePhysicsPatches.cs). Off: nothing of the site is solid.</summary>
    public static bool Collide = true;

    /// <summary>Kittens stand on vehicles that stand still (Physics/KittensOnVehicles.cs).</summary>
    public static bool KittensOnVehicles = true;

    /// <summary>The vehicle editor's craft stands in our VAB instead of the game's box (Editor/VabRoom.cs).</summary>
    public static bool EditorRoom = true;

    /// <summary>The VAB round the editor also when it is opened for a stock launch site (off: only for ours).</summary>
    public static bool EditorRoomEverywhere = true;
}
