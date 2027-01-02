using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    private bool ShowImprintPortrait => (!Busy || progress >= HideSuit) && Frozen;

    // Use the existing portrait viewport and the actual posed foil, including
    // its saved variant. Stock hull avoidance would push the lens inside.
    [HarmonyPatch(typeof(CrewPortraitPanel), "PositionFaceCam")]
    private static class Portrait
    {
        static bool Prefix(Camera camera, Vehicle vehicle, IVASeat seat)
        {
            if (For(seat.Parent) is not { ShowImprintPortrait: true }) return true;
            camera.NoRotation = true;
            if (camera.Following != vehicle)
                camera.SetFollow(vehicle, tidalLocking: false, changeControl: false, alert: false);
            var lens = seat.Parent.PositionVehicleAsmbOffset(new double3(.27, 0, -1.33));
            var axes = vehicle.Asmb2Cce * seat.Parent.Asmb2VehicleAsmb;
            camera.PositionCce = vehicle.PosAsmbToBody(lens).Transform(vehicle.Body2Cce);
            camera.LocalRotation = Camera.LookAtRotation(double3.UnitZ.Transform(axes), double3.UnitX.Transform(axes));
            return false;
        }
    }

    // Keep KSA's key bindings, remembered seat, and order. A berth is a
    // real crew slot for saves and habitat zones, but never an IVA viewpoint.
    [HarmonyPatch(typeof(IVAController))]
    private static class Cabin
    {
        [HarmonyPostfix, HarmonyPatch(nameof(IVAController.OnSwitchOn))]
        static void Enter(IVAController __instance) => SkipBerths(__instance, entering: true);

        [HarmonyPostfix, HarmonyPatch(nameof(IVAController.OnKey))]
        static void Cycle(IVAController __instance, bool __result)
        {
            if (__result) SkipBerths(__instance, entering: false);
        }

        private static void SkipBerths(IVAController controller, bool entering)
        {
            if (controller.Seat is not { } selected || For(selected.Parent) == null ||
                controller.Camera.Following is not Vehicle vehicle) return;
            var seats = vehicle.Parts.Modules.Get<IVASeat>();
            int index = 0;
            while (index < seats.Length && seats[index] != selected) index++;
            if (index == seats.Length) return;
            for (int remaining = seats.Length - 1; remaining > 0; remaining--)
            {
                if (++index == seats.Length) index = 0;
                var next = seats[index];
                if (For(next.Parent) != null) continue;
                controller.Seat = next;
                if (entering)
                {
                    var axes = vehicle.Asmb2Cce * next.Parent.Asmb2VehicleAsmb;
                    controller.Camera.LocalRotation = Camera.LookAtRotation(
                        next.ForwardAxisAsmb.Transform(axes), next.UpAxisAsmb.Transform(axes));
                }
                return;
            }
            // All berths. Follow the game's empty-vessel fallback on this view.
            foreach (var view in ViewportRegistry.GameViews)
                if (view.IvaController == controller && view.Mode == CameraMode.IVA)
                {
                    view.NextCameraMode();
                    return;
                }
        }
    }
}
