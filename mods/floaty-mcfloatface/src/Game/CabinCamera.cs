using System;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;
using MeowSci.KsaAbstractions;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// "Place Camera in IVA": follows a Floaty pod's vessel, switches the main camera to IVA in the Floaty cabin, unlocks
/// the free camera and puts it beside the seat A kitten looking across at the spawn point and window B
/// (<see cref="CabinLayout.IvaViewPoint"/>). Main thread only.
/// </summary>
internal static class CabinCamera
{
    public static bool Place(Vehicle pod, out string error) => Place(pod, null, null, null, out error);

    /// <summary>As <see cref="Place(Vehicle, out string)"/>, from <paramref name="at"/> looking at
    /// <paramref name="look"/> with <paramref name="up"/> (pod frame) when given: the harness's inspection shots.</summary>
    public static bool Place(Vehicle pod, double3? at, double3? look, double3? up, out string error)
    {
        error = "";
        if (Program.Editor != null || Program.MainViewport is not GameViewport viewport)
        {
            error = "Place the camera in flight.";
            return false;
        }
        if (FloatySeat(pod) is not { } seat)
        {
            error = $"{pod.Id} has no Floaty cabin seat.";
            return false;
        }

        var camera = viewport.GetCamera();
        if (!ReferenceEquals(camera.Following, pod))
        {
            // IVA follows the camera's vessel and drops back to orbit if that changes under it: leave IVA first.
            IvaCameraUnlock.Disable(returnToSeat: false);
            if (viewport.Mode == CameraMode.IVA)
                viewport.SetCameraMode(CameraMode.Orbit);
            viewport.BaseCamera.SetFollow(pod, tidalLocking: false, changeControl: true);
        }
        if (viewport.Mode != CameraMode.IVA)
            viewport.SetCameraMode(CameraMode.IVA);
        if (viewport.Mode != CameraMode.IVA)
        {
            error = "The camera did not switch to IVA.";
            return false;
        }

        // Sit in the Floaty cabin (a vessel can carry other pods), so the unlocked camera's frame is that cabin's.
        if (!IvaCameraUnlock.Enabled && !ReferenceEquals(viewport.IvaController.Seat, seat))
            viewport.IvaController.Seat = seat;
        if (!IvaCameraUnlock.Enable())
        {
            error = IvaCameraUnlock.LastError ?? "The IVA camera did not unlock.";
            return false;
        }
        var (px, py, pz) = CabinLayout.IvaViewPoint;
        var (tx, ty, tz) = CabinLayout.IvaViewTarget;
        if (!IvaCameraUnlock.PlaceInCabin(seat.Parent, at is { } a ? (a.X, a.Y, a.Z) : (px, py, pz),
                look is { } l ? (l.X, l.Y, l.Z) : (tx, ty, tz), up is { } u ? (u.X, u.Y, u.Z) : CabinLayout.IvaViewUp))
        {
            error = "The free camera is not on this vessel.";
            return false;
        }
        return true;
    }

    /// <summary>A seat of the Floaty interior on this vessel, or null.</summary>
    private static IVASeat? FloatySeat(Vehicle vehicle)
    {
        if (vehicle.IsDisposed)
            return null;
        foreach (var seat in vehicle.Parts.Modules.Get<IVASeat>())
        {
            if (string.Equals(seat.Parent.Template.Id, CabinLayout.InteriorPartId, StringComparison.Ordinal))
                return seat;
        }
        return null;
    }
}
