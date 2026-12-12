using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.HotPursuitLib;

public sealed partial class HotPursuitSubmod
{
    private bool _armed;
    private bool _armingThisFrame;
    private string? _placeStatus;
    private bool _placeStatusIsError;

    private void Arm()
    {
        _armed = true;
        _armingThisFrame = true;
        _placeStatus = null;
    }

    private void Disarm(string? status)
    {
        _armed = false;
        _armingThisFrame = false;
        _placeStatus = status;
        _placeStatusIsError = false;
    }

    public void RenderFloatingWindows()
    {
        FitFeedWindows();
        if (!_armed)
            return;

        DrawCursorHint();
        if (_armingThisFrame)
        {
            // The arm button itself is an ImGui click. Consume this frame so that the button
            // cannot also become the world placement click.
            _armingThisFrame = false;
            return;
        }
        if (Program.EditorFlag)
        {
            Disarm("Placement cancelled: cameras cannot be placed in the vehicle editor.");
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            Disarm("Placement cancelled.");
            return;
        }
        if (!ImGui.GetIO().WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (HotPursuitPicker.TryPick(_placementRange, out var pick))
            {
                if (Mount(pick.Vehicle, pick.Part, pick.Position, pick.Normal) is { } entry)
                {
                    _armed = false;
                    _placeStatus = $"Placed camera #{entry.Id} on {entry.TargetDescription}.";
                    _placeStatusIsError = false;
                    Console.WriteLine($"hot-pursuit: placed camera #{entry.Id} on {entry.TargetDescription} "
                                      + $"(hit {pick.Distance:0.0} m)");
                }
                else
                {
                    SetPlacementError("The hit surface has no usable tangent basis.");
                }
            }
            else
            {
                SetPlacementError($"Nothing hit within {_placementRange:0} m. Click again or press Esc.");
            }
        }
    }

    private void SetPlacementError(string message)
    {
        _placeStatus = message;
        _placeStatusIsError = true;
    }

    /// <summary>Mounts a camera 15 cm off <paramref name="position"/> on <paramref name="part"/>'s surface
    /// (both in the part's local assembly frame, as <see cref="HotPursuitPicker"/> returns them) and opens its
    /// viewport; null when the normal has no tangent basis. The placement click and the harness's
    /// <c>unscience.hotPursuit</c> both come here.</summary>
    internal HotPursuitCamera? Mount(Vehicle vehicle, Part part, double3 position, double3 normal)
    {
        var tangent = PickTangent(normal);
        if (tangent.LengthSquared() <= 0) return null;
        var entry = new HotPursuitCamera
        {
            VehicleId = vehicle.Id,
            PartInstanceId = part.InstanceId,
            Vehicle = vehicle,
            Part = part,
            SaveTarget = MeowSci.KsaAbstractions.Persistence.SavedPartReference.Capture(vehicle, part),
            MountPoint = position + normal * 0.15,
            SurfaceNormal = normal,
            MountTangent = tangent,
            Visible = true,
        };
        _cameras.Add(entry);
        TryOpenViewport(entry);
        return entry;
    }

    /// <summary>The panel's size fields and Resize button: clamps the requested feed size as the fields do, then
    /// asks the leased viewport for it, fitted to the game window.</summary>
    internal static void Resize(HotPursuitCamera entry, int width, int height)
    {
        entry.Width = ClampDimension(width);
        entry.Height = ClampDimension(height);
        ApplyResize(entry);
    }

    /// <summary>The size a feed of <paramref name="entry"/>'s requested size is given in this game window.</summary>
    internal static int2 FittedSize(HotPursuitCamera entry) => FitToGame(entry);

    private static double3 PickTangent(double3 normal)
    {
        var tangent = ProjectTangent(double3.UnitY, normal);
        if (tangent.LengthSquared() > 1e-20)
            return tangent;
        tangent = ProjectTangent(double3.UnitX, normal);
        return tangent.LengthSquared() > 1e-20 ? tangent : double3.Zero;
    }

    private static double3 ProjectTangent(double3 candidate, double3 normal)
    {
        var result = candidate - normal * double3.Dot(candidate, normal);
        var length = result.Length();
        return double.IsFinite(length) && length > 1e-10 ? result / length : double3.Zero;
    }

    private static void DrawCursorHint()
    {
        var drawList = ImGui.GetForegroundDrawList();
        var position = ImGui.GetMousePos() + new float2(18f, 18f);
        ImString hint = "Hot Pursuit: click a vehicle part to mount a camera (Esc/right-click cancels)";
        drawList.AddText(position + new float2(1f, 1f), ImColor8.Black, hint);
        drawList.AddText(position, ImColor8.White, hint);
    }
}
