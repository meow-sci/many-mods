using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Place mode: a chosen logo follows the cursor over vessels as a live, translucent preview; W/A/S/D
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
    private PlacedLogo? _replacing;
    private PartRaycast.PartHit? _hover;
    private double3 _hoverUp;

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

    /// <summary>The vessel under the cursor this frame, if any.</summary>
    public string? HoverVesselId => _hover?.Vehicle.Id;

    /// <summary>Raised when place mode ends (placed, cancelled or abandoned), with a status line.</summary>
    public event Action<string>? Ended;

    /// <summary>Raised when a logo was placed.</summary>
    public event Action<PlacedLogo>? Placed;

    /// <summary>Not offered in the vehicle editor yet (the editor's own clicks pick and grab parts).</summary>
    public const string NotInEditor = "Placing by hand works in flight; in the editor use Apply on the Vessel tab.";

    /// <summary>Starts placing <paramref name="logo"/>; false (and nothing changes) while the vehicle editor is open.</summary>
    public bool Begin(BrandLogo logo)
    {
        if (Program.EditorFlag)
            return false;
        Cancel();
        _logo = logo;
        _pose.Reset(_settings().PlaceSizeMetres);
        _hover = null;
        return true;
    }

    /// <summary>
    /// Places <paramref name="placed"/> again: it is hidden, the preview starts with its turn, flips and size, one
    /// click moves it there (whatever "keep placing" says) and Esc leaves it where it was. False in the editor.
    /// </summary>
    public bool BeginReplace(PlacedLogo placed)
    {
        if (Program.EditorFlag || placed.InEditor || !(placed.Width > 0) || !(placed.Height > 0))
            return false;
        Cancel();
        // The logo's own proportions, not its image's: it keeps the shape it was placed with.
        _logo = new BrandLogo(placed.Brand, placed.LogoFile, placed.ImagePath,
            (int)Math.Round(placed.Width * 10_000), (int)Math.Round(placed.Height * 10_000), LogoOrientation.Auto);
        _pose.Set(placed.RollDeg, placed.FlipX, placed.FlipY, Math.Max(placed.Width, placed.Height));
        _replacing = placed;
        placed.Hidden = true;
        _hover = null;
        return true;
    }

    public void Cancel(string status = "Placement cancelled.")
    {
        if (_logo == null)
            return;
        if (_replacing != null)
        {
            _replacing.Hidden = false;
            _replacing = null;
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
        if (Program.EditorFlag)
        {
            Cancel("Logos are placed in flight: leave the editor first.");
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
        if (!double.IsFinite(ray.Direction.X) || !PartRaycast.TryHitAny(camera, ray, PickRange, out var hit))
        {
            _layer.SetPreview(null);
            return;
        }

        var vehicleMatrix = hit.Vehicle.GetMatrixAsmb2Ego(camera);
        if (!VesselGeometry.TryDirectionInPart(in vehicleMatrix, hit.Part, VesselGeometry.VesselUp, out var up))
            up = double3.UnitY;
        _hover = hit;
        _hoverUp = up;

        var handle = _layer.ResolveImage(logo.Path, out _);
        if (handle == null)
        {
            _layer.SetPreview(null);
            return;
        }
        var (width, height) = _pose.Dimensions(logo.Aspect);
        var partMatrix = hit.Part.MatrixAsmb2Ego(in vehicleMatrix);
        if (!DecalFrame.TryComposeOnScaledSurface(hit.PositionLocal, hit.NormalLocal, up, _pose.RollDeg, width, height,
                Depth(width, height), in partMatrix, out var draw))
        {
            _layer.SetPreview(null);
            return;
        }
        draw.TextureId = (uint)handle.Value;
        draw.Alpha = (float)_settings().PreviewAlpha;
        draw.UvScale = new float2(_pose.FlipX ? -1f : 1f, _pose.FlipY ? -1f : 1f);
        _layer.SetPreview(draw);
    }

    /// <summary>During the UI pass: place on a world click, and draw the cursor hint.</summary>
    public void HandleInput()
    {
        if (_logo is not { } logo)
            return;
        DrawHint();
        if (ImGui.GetIO().WantCaptureMouse || !ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            return;
        if (_hover is not { } hit)
            return; // a click on empty space keeps place mode on

        if (_replacing is { } moving)
        {
            if (Build(logo, hit, _hoverUp) is not { } spot)
                return;
            moving.MoveTo(spot);
            moving.Hidden = false;
            moving.TextureHandle = _layer.ResolveImage(moving.ImagePath, out var state) ?? -1;
            moving.ImageState = state;
            _replacing = null;
            _logo = null;
            _hover = null;
            _layer.SetPreview(null);
            Console.WriteLine($"influenced: placed {logo.Brand}/{logo.FileName} again on {hit.Vehicle.Id}");
            Placed?.Invoke(moving);
            Ended?.Invoke($"Moved '{logo.FileName}' on {hit.Vehicle.Id}.");
            return;
        }

        var placed = Build(logo, hit, _hoverUp);
        if (placed == null)
            return;
        _layer.Add(placed);
        Console.WriteLine($"influenced: placed {logo.Brand}/{logo.FileName} on {hit.Vehicle.Id} "
                          + $"({placed.Width:0.00} x {placed.Height:0.00} m, {_pose.RollDeg:0} deg)");
        Placed?.Invoke(placed);
        if (!_settings().StayInPlaceMode && !ImGui.GetIO().KeyShift)
        {
            _logo = null;
            _hover = null;
            _layer.SetPreview(null);
            Ended?.Invoke($"Placed '{logo.FileName}' on {hit.Vehicle.Id}.");
        }
    }

    /// <summary>A logo where the cursor is, as the pose says (not added anywhere yet).</summary>
    private PlacedLogo? Build(BrandLogo logo, PartRaycast.PartHit hit, double3 up)
    {
        if (!PartAddress.TryCapture(hit.Vehicle, hit.Part, out var tree, out var sub))
            return null;
        var (width, height) = _pose.Dimensions(logo.Aspect);
        var placed = new PlacedLogo
        {
            Brand = logo.Brand,
            LogoFile = logo.FileName,
            ImagePath = logo.Path,
            VehicleId = hit.Vehicle.Id,
            TreePath = tree,
            SubPartPath = sub,
            PartTemplateId = hit.Part.Template.Id,
            PartInstanceId = hit.Part.InstanceId,
            Position = hit.PositionLocal,
            Normal = hit.NormalLocal,
            Up = up,
            RollDeg = _pose.RollDeg,
            FlipX = _pose.FlipX,
            FlipY = _pose.FlipY,
            Width = width,
            Height = height,
            Depth = Depth(width, height),
        };
        return placed;
    }

    /// <summary>Half the larger side, at least 0.3 m: deep enough to wrap a curved hull.</summary>
    public static double Depth(double width, double height) => Math.Max(0.3, 0.5 * Math.Max(width, height));

    private static readonly ImColor8 HintBackground = new(0, 0, 0, 190);
    private static readonly ImColor8 HintKeys = new(255, 214, 102);
    private const string CancelHint = "Esc to cancel";

    /// <summary>
    /// The keys beside the cursor, as the Settings tab lists them, plus "Esc to cancel", on a translucent black
    /// panel so they read over any hull or sky. Kept on screen near the edges.
    /// </summary>
    private static void DrawHint()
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
        var bodyWidth = MathF.Max(keysWidth + gap + actionsWidth, ImGui.CalcTextSize(CancelHint).X);
        var size = new float2(bodyWidth, lineHeight * (PlacementPose.KeyHints.Length + 1) + em * 0.3f) + padding * 2f;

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
    }
}
