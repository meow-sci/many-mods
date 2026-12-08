using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Place mode: a chosen logo follows the cursor over vessels as a live, translucent preview; W/A/S/D
/// rotate and flip it, Q/E size it, a left click sticks it on, Esc leaves. Game thread only.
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
    private PartRaycast.PartHit? _hover;
    private double3 _hoverUp;

    public PlacementMode(BrandingLayer layer, Func<InfluencedSettings> settings)
    {
        _layer = layer;
        _settings = settings;
    }

    public bool Active => _logo != null;
    public BrandLogo? Logo => _logo;
    public PlacementPose Pose => _pose;

    /// <summary>The vessel under the cursor this frame, if any.</summary>
    public string? HoverVesselId => _hover?.Vehicle.Id;

    /// <summary>Raised when place mode ends (placed, cancelled or abandoned), with a status line.</summary>
    public event Action<string>? Ended;

    /// <summary>Raised when a logo was placed.</summary>
    public event Action<PlacedLogo>? Placed;

    public void Begin(BrandLogo logo)
    {
        _logo = logo;
        _pose.Reset(_settings().PlaceSizeMetres);
        _hover = null;
    }

    public void Cancel(string status = "Placement cancelled.")
    {
        if (_logo == null)
            return;
        _logo = null;
        _hover = null;
        _layer.SetPreview(null);
        Ended?.Invoke(status);
    }

    public void OnKey(PlacementKey key)
    {
        _pose.Apply(key);
        if (key is PlacementKey.Grow or PlacementKey.Shrink)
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
        DrawHint(logo);
        if (ImGui.GetIO().WantCaptureMouse || !ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            return;
        if (_hover is not { } hit)
            return; // a click on empty space keeps place mode on

        var placed = Place(logo, hit, _hoverUp);
        if (placed == null)
            return;
        Placed?.Invoke(placed);
        if (!_settings().StayInPlaceMode && !ImGui.GetIO().KeyShift)
        {
            _logo = null;
            _hover = null;
            _layer.SetPreview(null);
            Ended?.Invoke($"Placed '{logo.FileName}' on {hit.Vehicle.Id}.");
        }
    }

    private PlacedLogo? Place(BrandLogo logo, PartRaycast.PartHit hit, double3 up)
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
        _layer.Add(placed);
        Console.WriteLine($"influenced: placed {logo.Brand}/{logo.FileName} on {hit.Vehicle.Id} "
                          + $"({width:0.00} x {height:0.00} m, {_pose.RollDeg:0} deg)");
        return placed;
    }

    /// <summary>Half the larger side, at least 0.3 m: deep enough to wrap a curved hull.</summary>
    public static double Depth(double width, double height) => Math.Max(0.3, 0.5 * Math.Max(width, height));

    private void DrawHint(BrandLogo logo)
    {
        var drawList = ImGui.GetForegroundDrawList();
        var position = ImGui.GetMousePos() + new float2(20f, 20f);
        var flips = (_pose.FlipX ? " mirrored" : "") + (_pose.FlipY ? " upside-down" : "");
        var target = _hover is { } hit ? $"on {hit.Vehicle.Id}" : "point at a vessel";
        ImString line1 = $"{logo.Brand} / {logo.FileName}  {target}";
        ImString line2 = $"{_pose.Size:0.0} m, {_pose.RollDeg:0} deg{flips}";
        ImString line3 = "click: place  A/D: rotate 15  W/S: flip  Q/E: size  Shift+click: keep placing  Esc: done";
        var lineHeight = ImGui.GetTextLineHeightWithSpacing();
        Shadowed(drawList, position, line1);
        Shadowed(drawList, position + new float2(0, lineHeight), line2);
        Shadowed(drawList, position + new float2(0, 2 * lineHeight), line3);
    }

    private static void Shadowed(ImDrawListPtr drawList, float2 position, ImString text)
    {
        drawList.AddText(position + new float2(1f, 1f), ImColor8.Black, text);
        drawList.AddText(position, ImColor8.White, text);
    }
}
