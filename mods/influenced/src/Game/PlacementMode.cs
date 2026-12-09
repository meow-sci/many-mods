using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Place mode: a chosen logo follows the cursor over vessels (or, in the vehicle editor, over the craft being built)
/// as a live, translucent preview; W/A/S/D
/// rotate and flip it, Q/E size it, a left click sticks it on, Esc leaves. Placing a logo again
/// (<see cref="BeginReplace"/>) starts from where it is turned and sized, hides it meanwhile, moves it on one click
/// and puts it back where it was on Esc. Game thread only.
/// </summary>
/// <remarks>
/// The hover pick and preview are composed in <see cref="UpdatePreview"/> (before the scene renders, so
/// the preview uses this frame's camera); the click is read in <see cref="HandleInput"/> during the UI
/// pass from ImGui's mouse state, after the game itself was told to ignore it (see <see cref="InputHooks"/>).
/// </remarks>
internal sealed class PlacementMode
{
    /// <summary>How far from the camera a vessel can be picked, metres.</summary>
    private const double PickRange = 5_000;

    private readonly BrandingLayer _layer;
    private readonly Func<InfluencedSettings> _settings;
    private readonly PlacementPose _pose = new(2.0);
    private BrandLogo? _logo;

    /// <summary>The image of the logo being placed: Loading while it is first built (the hint says so).</summary>
    private DecalImageState _imageState;

    /// <summary>The placed logo's image state this frame, for the harness.</summary>
    public DecalImageState ImageState => _imageState;
    private PlacedLogo? _replacing;
    private Hover? _hover;
    private bool _inEditor;

    /// <summary>The hull under the cursor: its target (a vessel or the editor's craft), (sub-)part, and the point, normal and "up" in that part's frame.</summary>
    private readonly record struct Hover(BrandTarget Target, Part Part, double3 Position, double3 Normal, double3 Up);

    public PlacementMode(BrandingLayer layer, Func<InfluencedSettings> settings)
    {
        _layer = layer;
        _settings = settings;
    }

    public bool Active => _logo != null;

    /// <summary>The placed logo being placed again, or null.</summary>
    public PlacedLogo? Replacing => _replacing;
    public BrandLogo? Logo => _logo;
    public PlacementPose Pose => _pose;

    /// <summary>The vessel under the cursor this frame (<see cref="BrandingLayer.EditorTargetId"/> for the editor's craft), if any.</summary>
    public string? HoverVesselId => _hover?.Target.Id;

    /// <summary>Raised when place mode ends (placed, cancelled or abandoned), with a status line.</summary>
    public event Action<string>? Ended;

    /// <summary>Raised when a logo was placed.</summary>
    public event Action<PlacedLogo>? Placed;

    /// <summary>Starts placing <paramref name="logo"/>, on vessels in flight or on the craft in the vehicle editor.</summary>
    public void Begin(BrandLogo logo)
    {
        Cancel();
        _inEditor = Program.EditorFlag;
        _logo = logo;
        _pose.Reset(_settings().PlaceSizeMetres);
        _hover = null;
    }

    /// <summary>
    /// Places <paramref name="placed"/> again: it is hidden, the preview starts with its turn, flips and size, one
    /// click moves it there (whatever "keep placing" says) and Esc leaves it where it was. A logo on the editor's
    /// craft moves on that craft, one on a vessel onto any vessel. False when it is not where the game is now.
    /// </summary>
    public bool BeginReplace(PlacedLogo placed)
    {
        if (placed.InEditor != Program.EditorFlag || !(placed.Width > 0) || !(placed.Height > 0))
            return false;
        Cancel();
        _inEditor = placed.InEditor;
        // The logo's own proportions, not its image's: it keeps the shape it was placed with.
        _logo = new BrandLogo(placed.Brand, placed.LogoFile, placed.ImagePath,
            (int)Math.Round(placed.Width * 10_000), (int)Math.Round(placed.Height * 10_000), LogoOrientation.Auto);
        _pose.Set(placed.RollDeg, placed.FlipX, placed.FlipY, Math.Max(placed.Width, placed.Height));
        _replacing = placed;
        placed.Hidden = true;
        _hover = null;
        return true;
    }

    /// <summary>The usual message when placing ends without a placement; placing a logo again says it stayed instead.</summary>
    public const string Cancelled = "Done placing.";

    public void Cancel(string status = Cancelled)
    {
        if (_logo == null)
            return;
        if (_replacing != null)
        {
            _replacing.Hidden = false;
            _replacing = null;
            if (ReferenceEquals(status, Cancelled))
                status = "Kept the logo where it was.";
        }
        _logo = null;
        _hover = null;
        _layer.SetPreview(null);
        Ended?.Invoke(status);
    }

    public void OnKey(PlacementKey key)
    {
        _pose.Apply(key);
        // Placing a logo again sizes that logo only, not the next new one.
        if (key is PlacementKey.Grow or PlacementKey.Shrink && _replacing == null)
            _settings().PlaceSizeMetres = _pose.Size;
    }

    /// <summary>Before the scene renders: pick the hull under the cursor and publish the preview.</summary>
    public void UpdatePreview()
    {
        _hover = null;
        if (_logo is not { } logo)
        {
            _layer.SetPreview(null);
            return;
        }
        // Asked every frame, hull or not, so a new image starts building at once and the hint can say it is loading.
        var handle = _layer.ResolveImage(logo.Path, out _imageState);
        if (Program.EditorFlag != _inEditor)
        {
            Cancel(_inEditor ? "Placing ended: the editor closed." : "Placing ended: the editor opened.");
            return;
        }
        if (_replacing != null && !_layer.Holds(_replacing))
        {
            Cancel("Placing ended: that logo was removed.");
            return;
        }

        var camera = Program.GetMainCamera();
        if (camera == null || ImGui.GetIO().WantCaptureMouse)
        {
            _layer.SetPreview(null);
            return;
        }
        var ray = Cursor.GetEgoRay(Program.MainViewport);
        if (!double.IsFinite(ray.Direction.X) || !TryPick(camera, ray, out var target, out var part,
                out var position, out var normal, out var craftMatrix))
        {
            _layer.SetPreview(null);
            return;
        }

        if (!VesselGeometry.TryDirectionInPart(in craftMatrix, part, VesselGeometry.VesselUp, out var up))
            up = double3.UnitY;
        _hover = new Hover(target, part, position, normal, up);

        if (handle == null)
        {
            _layer.SetPreview(null);
            return;
        }
        var (width, height) = _pose.Dimensions(logo.Aspect);
        var partMatrix = part.MatrixAsmb2Ego(in craftMatrix);
        if (!DecalFrame.TryComposeOnScaledSurface(position, normal, up, _pose.RollDeg, width, height,
                Depth(width, height), in partMatrix, out var draw))
        {
            _layer.SetPreview(null);
            return;
        }
        draw.TextureId = (uint)handle.Value;
        draw.Alpha = (float)_settings().PreviewAlpha;
        draw.UvScale = new float2(_pose.FlipX ? -1f : 1f, _pose.FlipY ? -1f : 1f);
        draw.UvRect = _layer.FrameNow(logo.Path, _replacing?.Animate ?? true, _replacing?.AnimationSpeed ?? 1.0);
        _layer.SetPreview(draw);
    }

    /// <summary>
    /// The nearest hull under <paramref name="ray"/>: any vessel in flight; in the editor, the craft being built (loose
    /// parts not attached to it are left out: a logo stays only while its part is on the craft).
    /// </summary>
    private static bool TryPick(Camera camera, Ray ray, out BrandTarget target, out Part part, out double3 position,
        out double3 normal, out double4x4 craftMatrix)
    {
        target = default;
        part = null!;
        position = normal = default;
        craftMatrix = default;
        if (Program.EditorFlag)
        {
            if (Program.Editor is not { } editor || editor.EditingSpace.Parts is not { IsDisposed: false } parts)
                return false;
            craftMatrix = editor.EditingSpace.GetMatrixAsmb2Ego(camera);
            if (!PartRaycast.TryHitParts(parts.Parts, in craftMatrix, ray, PickRange, out part, out position,
                    out normal, out _))
                return false;
            target = BrandTarget.Of(editor);
            return true;
        }
        if (!PartRaycast.TryHitAny(camera, ray, PickRange, out var hit))
            return false;
        target = BrandTarget.Of(hit.Vehicle);
        part = hit.Part;
        position = hit.PositionLocal;
        normal = hit.NormalLocal;
        craftMatrix = hit.Vehicle.GetMatrixAsmb2Ego(camera);
        return true;
    }

    /// <summary>During the UI pass: place on a world click, and draw the cursor hint.</summary>
    public void HandleInput()
    {
        if (_logo is not { } logo)
            return;
        DrawHint(_imageState);
        if (ImGui.GetIO().WantCaptureMouse || !ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            return;
        if (_imageState != DecalImageState.Ready)
            return; // nothing to see yet: a click would place a logo blind
        if (_hover is not { } hit)
            return; // a click on empty space keeps place mode on

        if (_replacing is { } moving)
        {
            if (Build(logo, hit) is not { } spot)
                return;
            moving.MoveTo(spot);
            moving.Hidden = false;
            _layer.ResolveImageOf(moving);
            _replacing = null;
            _logo = null;
            _hover = null;
            _layer.SetPreview(null);
            Console.WriteLine($"influenced: placed {logo.Brand}/{logo.FileName} again on {hit.Target.Name}");
            Placed?.Invoke(moving);
            Ended?.Invoke($"Moved '{logo.FileName}' on {hit.Target.Name}.");
            return;
        }

        var placed = Build(logo, hit);
        if (placed == null)
            return;
        _layer.Add(placed);
        Console.WriteLine($"influenced: placed {logo.Brand}/{logo.FileName} on {hit.Target.Name} "
                          + $"({placed.Width:0.00} x {placed.Height:0.00} m, {_pose.RollDeg:0} deg)");
        Placed?.Invoke(placed);
        if (!_settings().StayInPlaceMode && !ImGui.GetIO().KeyShift)
        {
            _logo = null;
            _hover = null;
            _layer.SetPreview(null);
            Ended?.Invoke($"Placed '{logo.FileName}' on {hit.Target.Name}.");
        }
    }

    /// <summary>A logo where the cursor is, as the pose says (not added anywhere yet).</summary>
    private PlacedLogo? Build(BrandLogo logo, Hover hit)
    {
        var (width, height) = _pose.Dimensions(logo.Aspect);
        var placed = new PlacedLogo
        {
            Brand = logo.Brand,
            LogoFile = logo.FileName,
            ImagePath = logo.Path,
            PartTemplateId = hit.Part.Template.Id,
            Position = hit.Position,
            Normal = hit.Normal,
            Up = hit.Up,
            RollDeg = _pose.RollDeg,
            FlipX = _pose.FlipX,
            FlipY = _pose.FlipY,
            Width = width,
            Height = height,
            Depth = Depth(width, height),
        };
        return _layer.TryAnchor(hit.Target, hit.Part, placed) ? placed : null;
    }

    /// <summary>Half the larger side, at least 0.3 m: deep enough to wrap a curved hull.</summary>
    public static double Depth(double width, double height) => Math.Max(0.3, 0.5 * Math.Max(width, height));

    private static readonly ImColor8 HintBackground = new(0, 0, 0, 190);
    private static readonly ImColor8 HintKeys = new(255, 214, 102);
    private static readonly ImColor8 HintFailed = new(255, 120, 110);
    private const string CancelHint = "Esc to cancel";
    private const string FailedHint = "This image could not be loaded";

    // "Loading." to "Loading. . .", one dot more every LoadingStepMs: made once, so the hint allocates nothing.
    private static readonly string[] LoadingHints = { "Loading.", "Loading. .", "Loading. . ." };
    private const double LoadingStepMs = 400;
    private static readonly System.Diagnostics.Stopwatch LoadingClock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>The status line under the keys (after a blank line), or null when the image is ready.</summary>
    private static string? StatusHint(DecalImageState state) => state switch
    {
        DecalImageState.Loading => LoadingHints[(int)(LoadingClock.Elapsed.TotalMilliseconds / LoadingStepMs) % LoadingHints.Length],
        DecalImageState.Failed or DecalImageState.Missing => FailedHint,
        _ => null,
    };

    /// <summary>
    /// The keys beside the cursor, as the Settings tab lists them, plus "Esc to cancel", on a translucent black
    /// panel so they read over any hull or sky. Kept on screen near the edges. While the image is first being built
    /// (a new or changed image, prepared in the background), a blank line and "Loading." with dots counting up to
    /// three say why nothing shows yet; a failed image says so instead.
    /// </summary>
    private static void DrawHint(DecalImageState state)
    {
        var drawList = ImGui.GetForegroundDrawList();
        var em = ImGui.GetFontSize();
        var padding = new float2(em * 0.6f, em * 0.45f);
        var lineHeight = ImGui.GetTextLineHeightWithSpacing();
        var gap = em * 0.8f;

        var keysWidth = 0f;
        var actionsWidth = 0f;
        foreach (var (keys, action) in PlacementPose.KeyHints)
        {
            keysWidth = MathF.Max(keysWidth, ImGui.CalcTextSize(keys).X);
            actionsWidth = MathF.Max(actionsWidth, ImGui.CalcTextSize(action).X);
        }
        var status = StatusHint(state);
        var bodyWidth = MathF.Max(keysWidth + gap + actionsWidth, ImGui.CalcTextSize(CancelHint).X);
        if (status != null) // sized for the longest status, so the panel does not twitch as the dots count
            bodyWidth = MathF.Max(bodyWidth, ImGui.CalcTextSize(status == FailedHint ? FailedHint : LoadingHints[^1]).X);
        var lines = PlacementPose.KeyHints.Length + 1 + (status != null ? 2 : 0);
        var size = new float2(bodyWidth, lineHeight * lines + em * 0.3f) + padding * 2f;

        var display = ImGui.GetIO().DisplaySize;
        var origin = ImGui.GetMousePos() + new float2(em * 1.4f, em * 1.4f);
        if (origin.X + size.X > display.X)
            origin.X = MathF.Max(0f, ImGui.GetMousePos().X - em * 1.4f - size.X);
        if (origin.Y + size.Y > display.Y)
            origin.Y = MathF.Max(0f, ImGui.GetMousePos().Y - em * 1.4f - size.Y);

        drawList.AddRectFilled(origin, origin + size, HintBackground, em * 0.35f);
        var line = origin + padding;
        foreach (var (keys, action) in PlacementPose.KeyHints)
        {
            ImString keysText = keys;
            ImString actionText = action;
            drawList.AddText(line + new float2(keysWidth - ImGui.CalcTextSize(keys).X, 0f), HintKeys, keysText);
            drawList.AddText(line + new float2(keysWidth + gap, 0f), ImColor8.White, actionText);
            line.Y += lineHeight;
        }
        line.Y += em * 0.3f;
        ImString cancel = CancelHint;
        drawList.AddText(line, ImColor8.White, cancel);
        if (status != null)
        {
            line.Y += lineHeight * 2f; // a full blank line, then the status
            ImString statusText = status;
            drawList.AddText(line, status == FailedHint ? HintFailed : HintKeys, statusText);
        }
    }
}
