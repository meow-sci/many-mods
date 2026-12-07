using Brutal.Numerics;
using Brutal.VulkanApi;
using KSA;
using purrTTY.Display.Configuration;
using purrTTY.Display.Ghostty;
using purrTTY.Display.Theming;
using purrTTY.GameMod.InWorld.Display;
using purrTTY.GameMod.InWorld.Settings;
using TerminalKit.Brutal;

namespace purrTTY.GameMod.InWorld;

/// <summary>
///     One in-world terminal: a dedicated shell session, or a view of an in-game PTY when
///     <see cref="InWorldTerminalRecord.PtyId"/> is set (<see cref="InWorldTerminalRenderer"/>),
///     drawn as a TerminalKit world grid straight into the scene pass, placed by an
///     <see cref="InWorldQuad"/> (part anchor or camera billboard). Implements
///     <see cref="INamedTerminal"/> so it appears in the shared terminal-target registry (the theme
///     picker) alongside 2D windows.
///     <para>
///         No GPU object belongs to the instance itself: the grid's instance buffers come from the
///         shared TerminalKit renderer, which retires them on dispose and frees them once no frame
///         in flight uses them. The constructor self-registers in the target registry and
///         <see cref="Dispose()"/> unregisters. Main thread only.
///     </para>
/// </summary>
public sealed class InWorldTerminalInstance : INamedTerminal, IDisposable
{
    private readonly InWorldTerminalRecord _record;
    private InWorldTerminalRenderer? _content;
    private InWorldQuad? _quad;
    private bool _hasFocus;
    private bool _registered;
    private bool _disposed;

    /// <summary>This terminal's configuration (placement read live by the quad).</summary>
    public InWorldTerminalRecord Record => _record;

    /// <summary>The dedicated terminal content renderer (its own shell session + grid).</summary>
    public InWorldTerminalRenderer Content => _content!;

    /// <summary>True when this instance is a camera billboard (no ego-space raycast / click-to-focus).</summary>
    public bool IsBillboard => _record.IsBillboard;

    /// <summary>True once a draw/frame failure has retired this instance; the coordinator prunes it.</summary>
    public bool IsFailed { get; private set; }

    /// <inheritdoc/>
    public string Name => _record.Name;

    /// <inheritdoc/>
    public TerminalKind Kind => TerminalKind.InWorld;

    /// <inheritdoc/>
    public bool HasFocus
    {
        get => _hasFocus;
        internal set
        {
            _hasFocus = value;
            // Drive the content cursor (solid when focused, hollow when not).
            if (_content != null)
            {
                _content.HasFocus = value;
            }
        }
    }

    public InWorldTerminalInstance(ThemeConfiguration config, ThemeCatalog catalog, InWorldTerminalRecord record)
    {
        _record = record;
        _content = record.PtyId > 0
            ? new InWorldTerminalRenderer(config, catalog, record.PtyId, record.ViewTag, record.ThemeName)
            : new InWorldTerminalRenderer(config, catalog, record.Launch, record.ThemeName);
        _quad = new InWorldQuad(record);

        // Register only after a successful build (the coordinator assigns a unique name first, so
        // this always succeeds).
        _registered = TerminalTargetRegistry.Register(this);
    }

    /// <summary>Ticks the session and re-builds the grid rows that changed (every game frame).</summary>
    public void Frame(double dt) => _content?.Tick(_record.Cols, _record.Rows, _record.PanelWidthMeters, _record.PanelHeightMeters);

    /// <summary>
    ///     Records this terminal into the scene pass (<see cref="Patches.RenderTranslucencyPassPatch"/>'s
    ///     rendering scope). The grid maps onto the quad's local square (-0.5..0.5) with its own
    ///     proportions kept (<see cref="InWorldTerminalRenderer.Fit"/>): centred, as large as fits,
    ///     grid pixel (0, 0) at its top-left corner. The bars beside it are part of the background
    ///     fill; the mouse mapping goes through the same fit.
    /// </summary>
    public void RecordDraw(CommandBuffer commandBuffer, VkFormat colorFormat, VkFormat depthFormat, VkSampleCountFlags samples)
    {
        if (_content is not { } content || _quad is not { } quad || !quad.TryComputeMvp(out float4x4 mvp, out bool onTop))
        {
            return;
        }

        float width = content.GridPixelWidth;
        float height = content.GridPixelHeight;
        if (width <= 0f || height <= 0f)
        {
            return;
        }

        // Grid pixels (y down) -> quad local (y up, centred, the grid covering ScaleX x ScaleY of the
        // quad) -> clip. Row-vector convention.
        var fit = content.Fit;
        float4x4 gridToLocal = float4x4.CreateScale(fit.ScaleX / width, -fit.ScaleY / height, 1f)
            * float4x4.CreateTranslation(new float3(-0.5f * fit.ScaleX, 0.5f * fit.ScaleY, 0f));
        float4x4 gridToClip = gridToLocal * mvp;
        Program.SetViewport(commandBuffer);
        var target = new GridDrawTarget(colorFormat, depthFormat, samples,
            onTop ? GridTargetKind.WorldOnTop : GridTargetKind.WorldDepthTested);
        content.RecordDraw(commandBuffer, target, gridToClip, _record.Brightness);
    }

    /// <summary>
    ///     Where the centre of the 1-based cell (<paramref name="row"/>, <paramref name="col"/>) of a
    ///     <paramref name="cols"/> x <paramref name="rows"/> grid is on the main camera's screen (the
    ///     units of <c>Cursor</c> and ImGui's pointer), through the same mapping as
    ///     <see cref="RecordDraw"/>; null when it is behind the camera or not placed. Harness use.
    /// </summary>
    public float2? CellScreenPoint(float row, float col, int cols, int rows)
    {
        if (_content is not { } content || _quad is not { } quad || !quad.TryComputeMvp(out float4x4 mvp, out _)
            || Program.GetMainCamera() is not { } camera)
        {
            return null;
        }

        var fit = content.Fit;
        float u = (col - 0.5f) / cols, v = (row - 0.5f) / rows;
        var local = new float4(-0.5f * fit.ScaleX + u * fit.ScaleX, 0.5f * fit.ScaleY - v * fit.ScaleY, 0f, 1f);
        var clip = float4.Transform(local, mvp);
        if (clip.W <= 0f)
        {
            return null;
        }

        return camera.NdcToScreen(new float3(clip.X / clip.W, clip.Y / clip.W, clip.Z / clip.W));
    }

    /// <summary>Ego-space ray-tests the quad (part mode, or a click-to-focus billboard); see <see cref="InWorldQuad.TryRaycast"/>.</summary>
    public bool TryRaycast(Ray ray, out double t, out float2 uv) => _quad!.TryRaycast(ray, out t, out uv);

    /// <summary>Retires this instance after a GPU draw/frame failure; the coordinator prunes + disposes it.</summary>
    public void MarkFailed() => IsFailed = true;

    /// <summary>Applies a theme bundle live (colors + font + opacity + cursor).</summary>
    public void ApplyTheme(ThemeDefinition theme)
    {
        _record.ThemeName = theme.Name;
        _content?.ApplyTheme(theme);
    }

    /// <summary>Live in-world background opacity (0..1); drives the quad's transparency.</summary>
    public float BackgroundOpacity => _content?.BackgroundOpacity ?? 1f;

    /// <summary>Live in-world foreground (text) opacity (0..1).</summary>
    public float ForegroundOpacity => _content?.ForegroundOpacity ?? 1f;

    /// <summary>Live in-world cell-background opacity (0..1).</summary>
    public float CellBackgroundOpacity => _content?.CellBackgroundOpacity ?? 1f;

    /// <summary>Sets the three live opacities (0..1), forwarded to the content renderer. Session-only.</summary>
    public void SetOpacities(float background, float foreground, float cellBackground)
        => _content?.SetOpacities(background, foreground, cellBackground);

    /// <summary>
    ///     Live grid resize: commits the new cols x rows to the record; the next tick resizes the
    ///     session (the running app reflows, SIGWINCH-style, exactly like dragging a 2D window) and
    ///     the grid. The panel keeps its size in the world, so its cells change shape. Main thread.
    /// </summary>
    public bool TrySetGridSize(int cols, int rows)
    {
        if (_disposed || IsFailed)
        {
            return false;
        }

        _record.Cols = Math.Clamp(cols, 8, 400);
        _record.Rows = Math.Clamp(rows, 4, 200);
        return true;
    }

    /// <inheritdoc/>
    public bool TryRename(string newName)
    {
        string trimmed = newName.Trim();
        if (!TerminalTargetRegistry.IsNameAvailable(trimmed, this))
        {
            return false;
        }

        _record.Name = trimmed;
        return true;
    }

    /// <summary>
    ///     Drops this instance from the target registry immediately (so it leaves the
    ///     theme picker / manager list at once) without freeing its GPU resources —
    ///     the coordinator frees those later via deferred teardown. Idempotent.
    /// </summary>
    public void UnregisterNow()
    {
        if (_registered)
        {
            TerminalTargetRegistry.Unregister(this);
            _registered = false;
        }
    }

    public void Dispose() => Dispose(freeGpu: true);

    /// <summary>
    ///     Disposes the instance. <paramref name="freeGpu"/> = false at game shutdown, where the game
    ///     has already destroyed the device: the grid's buffers are left for the process exit. The
    ///     shell session (device-free) is closed either way.
    /// </summary>
    public void Dispose(bool freeGpu)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterNow();
        try { _content?.Dispose(freeGpu); } catch { /* best-effort */ }
        _content = null;
        _quad = null;
    }
}
