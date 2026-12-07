using purrTTY.Core.Terminal;

namespace purrTTY.GameMod.InWorld.Settings;

/// <summary>
///     In-memory configuration for one in-world terminal: its
///     name, fixed grid size, anchor mode, and the per-mode placement. <b>Session
///     only</b> — created via the menu / manager dialog and never persisted, so a
///     created terminal does not survive a game reload. Two anchor modes share the
///     same quad: <see cref="ModePart"/> anchors to a vehicle Part/SubPart (occludes
///     correctly), <see cref="ModeBillboard"/> pins the quad in the camera's view
///     (a HUD panel).
///     <para>
///         The grid is fixed at <see cref="Cols"/>×<see cref="Rows"/>; its size in grid
///         pixels is derived from it and the configured font's cell size (so the terminal
///         is exactly that many columns/rows), and it is fitted onto the panel with those
///         proportions kept (centred, the bars beside it filled with the background); the
///         panel never resizes the terminal.
///     </para>
/// </summary>
public sealed class InWorldTerminalRecord
{
    public const string ModePart = "part";
    public const string ModeBillboard = "billboard";

    /// <summary>
    ///     User-facing name; the unique addressing key once instances register with
    ///     the terminal target registry (phase 6). One instance today defaults to this.
    /// </summary>
    public string Name { get; set; } = "In-World";

    /// <summary>Fixed terminal grid width in columns.</summary>
    public int Cols { get; set; } = 100;

    /// <summary>Fixed terminal grid height in rows.</summary>
    public int Rows { get; set; } = 30;

    /// <summary>Shell launch options for this terminal's session; null = the configured default shell.</summary>
    public ProcessLaunchOptions? Launch { get; set; }

    /// <summary>Named theme applied to this terminal; null = the global selected theme.</summary>
    public string? ThemeName { get; set; }

    /// <summary>Anchor mode: <see cref="ModePart"/> or <see cref="ModeBillboard"/>.</summary>
    public string Mode { get; set; } = ModePart;

    // --- Part-anchored mode ---

    /// <summary>Id of the anchor vehicle. Empty = follow the controlled vehicle.</summary>
    public string TargetVehicleId { get; set; } = "";

    /// <summary>Id of the anchor top-level Part within the target vehicle. Empty = its first part.</summary>
    public string TargetPartId { get; set; } = "";

    /// <summary>
    ///     Which of the vehicle's top-level parts with <see cref="TargetPartId"/> to anchor to, counting
    ///     from 0 in the vehicle's part order. The vehicle editor gives every copy of a part the
    ///     template's id, so a craft with two Flat Terminals has two parts with the same id.
    /// </summary>
    public int TargetPartIndex { get; set; }

    /// <summary>Id of a SubPart of <see cref="TargetPartId"/> to anchor to instead. Empty = the part itself.</summary>
    public string TargetSubPartId { get; set; } = "";

    /// <summary>
    ///     When true and the anchor is a purrTTY screen (<see cref="TerminalScreen"/>), the panel fills
    ///     the screen exactly and keeps doing so: every frame its size is the screen's size including
    ///     the part's scale, with no offset or rotation, so the panel's top is the edge with the red
    ///     marker. The placement fields below then just mirror the screen.
    /// </summary>
    public bool FitScreen { get; set; }

    public float PartOffsetX { get; set; }
    public float PartOffsetY { get; set; }
    public float PartOffsetZ { get; set; } = 2f;
    public float PartRotationX { get; set; }
    public float PartRotationY { get; set; }
    public float PartRotationZ { get; set; }
    public float PartWidthMeters { get; set; } = 2f;
    public float PartHeightMeters { get; set; } = 2f;

    // --- Camera-billboard mode ---

    /// <summary>Distance from the camera, in metres, the billboard panel sits at.</summary>
    public float BillboardDistance { get; set; } = 5f;
    public float BillboardOffsetX { get; set; }
    public float BillboardOffsetY { get; set; }
    public float BillboardWidthMeters { get; set; } = 3f;
    public float BillboardHeightMeters { get; set; } = 2f;

    /// <summary>
    ///     View-space rotation (degrees) about the panel's own centre, applied before it
    ///     is pushed to <see cref="BillboardDistance"/>. Tilts the camera-locked panel so
    ///     it reads as perspective-distorted (X = pitch/keystone, Y = yaw, Z = in-plane spin).
    /// </summary>
    public float BillboardRotationX { get; set; }
    public float BillboardRotationY { get; set; }
    public float BillboardRotationZ { get; set; }

    /// <summary>When true the billboard ignores depth (always-on-top HUD); otherwise it is occluded.</summary>
    public bool BillboardAlwaysOnTop { get; set; } = true;

    /// <summary>
    ///     When true a camera billboard can be focused by clicking its quad (an ego-space
    ///     ray pick, like a part-anchored terminal), and forwards app-mouse to its shell;
    ///     when false (default) the billboard is focus-from-menu only. No effect in part
    ///     mode (those always click-to-focus).
    /// </summary>
    public bool BillboardClickToFocus { get; set; }

    /// <summary>
    ///     Display brightness of the panel, like a backlit screen's setting. The panel's colours are
    ///     mapped through the inverse of KSA's exposure and tone mapping, so at 1 it shows its theme's
    ///     colours as the 2D terminal window does whatever the scene's lighting; lower values dim it
    ///     (display-linear). Values above 1 only brighten what is below white. Not persisted yet
    ///     (every panel starts at the default).
    /// </summary>
    public float Brightness { get; set; } = DefaultBrightness;

    /// <summary>
    ///     The in-game PTY this panel views (<c>PTY[n]</c>), or 0 for its own shell. A PTY panel is
    ///     one of the PTY's views: it draws the PTY's shared screen at the PTY's size (letterboxed)
    ///     and sends keys and clicks to the kFS program on it; <see cref="Cols"/>/<see cref="Rows"/>
    ///     and <see cref="Launch"/> are not used.
    /// </summary>
    public int PtyId { get; set; }

    /// <summary>The view tag this panel's input carries when the program asked for tags (<c>?7700</c>).</summary>
    public int ViewTag { get; set; }

    /// <summary>The default <see cref="Brightness"/>.</summary>
    public const float DefaultBrightness = 1f;

    /// <summary>True when <see cref="Mode"/> selects the camera-billboard anchor.</summary>
    public bool IsBillboard => string.Equals(Mode, ModeBillboard, StringComparison.OrdinalIgnoreCase);

    /// <summary>The active mode's panel width in metres.</summary>
    public float PanelWidthMeters => IsBillboard ? BillboardWidthMeters : PartWidthMeters;

    /// <summary>The active mode's panel height in metres.</summary>
    public float PanelHeightMeters => IsBillboard ? BillboardHeightMeters : PartHeightMeters;

    /// <summary>A field-by-field copy — used to recreate an instance with a changed size/shell.</summary>
    public InWorldTerminalRecord Clone() => new()
    {
        Name = Name,
        Cols = Cols,
        Rows = Rows,
        Launch = Launch,
        ThemeName = ThemeName,
        Mode = Mode,
        TargetVehicleId = TargetVehicleId,
        TargetPartId = TargetPartId,
        TargetPartIndex = TargetPartIndex,
        TargetSubPartId = TargetSubPartId,
        FitScreen = FitScreen,
        PartOffsetX = PartOffsetX,
        PartOffsetY = PartOffsetY,
        PartOffsetZ = PartOffsetZ,
        PartRotationX = PartRotationX,
        PartRotationY = PartRotationY,
        PartRotationZ = PartRotationZ,
        PartWidthMeters = PartWidthMeters,
        PartHeightMeters = PartHeightMeters,
        BillboardDistance = BillboardDistance,
        BillboardOffsetX = BillboardOffsetX,
        BillboardOffsetY = BillboardOffsetY,
        BillboardWidthMeters = BillboardWidthMeters,
        BillboardHeightMeters = BillboardHeightMeters,
        BillboardRotationX = BillboardRotationX,
        BillboardRotationY = BillboardRotationY,
        BillboardRotationZ = BillboardRotationZ,
        BillboardAlwaysOnTop = BillboardAlwaysOnTop,
        BillboardClickToFocus = BillboardClickToFocus,
        Brightness = Brightness,
        PtyId = PtyId,
        ViewTag = ViewTag,
    };
}
