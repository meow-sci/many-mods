using System.Reflection.Emit;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    private double reachZoom, cabinZoom;

    private void FocusChamber()
    {
        if (Parent.Tree?.OwningVehicle is not { IsDisposed: false } vessel ||
            ViewportRegistry.GameViews.IsEmpty) return;
        var viewport = Program.MainViewport;
        if (viewport.Mode != CameraMode.Orbit) viewport.SetCameraMode(CameraMode.Orbit);
        var camera = viewport.BaseCamera;
        camera.SetFollow(vessel, tidalLocking: true, changeControl: true, alert: false);

        // Stock orbit cameras cannot roll freely. Pick the native up axis
        // closest to the tube's head, favouring Chase on a rotating vessel.
        var view = vessel.OrbitView;
        view.OffsetPart = Parent;
        var tube = vessel.Body2Cce * Parent.Asmb2VehicleAsmb;
        var head = double3.UnitX.Transform(tube);
        var flip = doubleQuat.CreateFromAxisAngle(double3.UnitX, Math.PI);
        var frame = vessel.GetHelm2Cce() * flip;
        var reference = CameraReferenceFrame.Chase;
        double best = double3.Dot(head, double3.UnitZ.Transform(frame)) + .08;
        void Consider(CameraReferenceFrame kind, doubleQuat axes)
        {
            double score = double3.Dot(head, double3.UnitZ.Transform(axes));
            if (score > best) (best, reference, frame) = (score, kind, axes);
        }
        if (vessel.GetEnu2Cce() is { } surface) Consider(CameraReferenceFrame.Surface, surface);
        Consider(CameraReferenceFrame.Stars, doubleQuat.Identity);
        view.ReferenceFrame = reference;
        var ray = new double3(-.10, -.39, 1).Normalized().Transform(tube);
        var local = ray.Transform(frame.Inverse());
        view.Azimuth = Math.Atan2(local.Y, local.X);
        view.Elevation = Math.Asin(Math.Clamp(local.Z, -.999999, .999999));

        // Open wide enough to include the approaching suit, then let the
        // native zoom spring settle on the chamber as the arm pulls in.
        double slope = Math.Tan(Math.Clamp(camera.GetFieldOfView() * .5, .01, 1.48));
        double aspect = Math.Max(.5, camera.AspectRatio);
        var side = double3.Cross(ray, double3.UnitZ.Transform(frame)).NormalizeOrZero();
        var up = double3.Cross(side, ray);
        var suit = ((Waking ? exitWaist : contactPoint) * Parent.ScaleTotal).Transform(tube);
        double halfHeight = Math.Max(Math.Abs(double3.Dot(up, suit)) + .94,
            (Math.Abs(double3.Dot(side, suit)) + .94) / aspect);
        double wide = halfHeight / slope - double3.Dot(suit, ray) + .38;
        double radius = Math.Max(.001, vessel.MeanRadius);
        cabinZoom = (1.25 + Math.Max(1.55, 1.95 / aspect) / slope) * Parent.ScaleTotal.X / radius;
        view.DistancePower = reachZoom = Math.Max(wide / radius, cabinZoom);
        Snap(viewport.OrbitController, view, Parent.PositionVehicleAsmb);
    }

    private void FrameBoarding(Vehicle vessel)
    {
        if (reachZoom <= cabinZoom || vessel != Program.ControlledVehicle) return;
        var view = vessel.OrbitView;
        if (view.OffsetPart == Parent && view.DistancePower == reachZoom)
            view.DistancePower = cabinZoom;
    }

    // Seed the orbit controller's springs once. Otherwise a long camera jump
    // or the prior vessel pivot can hide the entire reach. Leave subsequent
    // camera input alone. Missing smoothing fields fall back to stock easing.
    private static void Snap(OrbitController controller, OrbitView view, double3 pivot)
    {
        controller.AnimateFocusChange = false;
        controller.Azimuth = view.Azimuth;
        controller.Elevation = view.Elevation;
        controller.DistancePower = view.DistancePower;
        Seed("_lastReference", view.ReferenceFrame);
        Seed("_animProgress", 1.2);
        Seed("_focusGeom", pivot);
        Seed("_focusVelGeom", double3.Zero);
        Seed("_prevViewAzimuth", view.Azimuth);
        Seed("_prevViewElevation", view.Elevation);
        Seed("_prevViewDistancePower", view.DistancePower);
        Seed("_azimuthVel", 0d);
        Seed("_elevationVel", 0d);
        Seed("_distancePowerVel", 0d);

        void Seed(string field, object value) =>
            typeof(OrbitController).GetField(field, AccessTools.all)?.SetValue(controller, value);
    }

    // Stock SpawnEva unconditionally selects the suit, even clearing held
    // vessel inputs. Skip only its camera/control block for our exact seat.
    // The suit, resources, roster and final tree update remain stock.
    [HarmonyPatch(typeof(EVADoor), nameof(EVADoor.SpawnEva))]
    private static class KeepView
    {
        private static bool Releasing(IVASeat seat) =>
            For(seat.Parent) is { CheckingExit: true, Waking: true } tube && tube.Seat == seat;

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var setFollow = AccessTools.Method(typeof(Camera), nameof(Camera.SetFollow));
            var setControl = AccessTools.PropertySetter(typeof(Program), nameof(Program.ControlledVehicle));
            var update = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.UpdateAfterPartTreeModification));
            int follow = code.FindIndex(i => i.Calls(setFollow));
            int control = code.FindIndex(i => i.Calls(setControl));
            int start = code.FindIndex(i => i.operand is System.Reflection.MethodInfo { Name: "get_MeanRadius" }) - 1;
            int resume = code.FindIndex(i => i.Calls(update)) - 1;
            if (start < 0 || start >= follow || control <= follow || resume <= control ||
                !code[start].IsLdarg(1) || !code[resume].IsLdloc())
                throw new InvalidOperationException("Recheck EVADoor.SpawnEva camera block for this KSA build.");
            var done = generator.DefineLabel();
            code[resume].labels.Add(done);
            code.InsertRange(start, [
                new CodeInstruction(OpCodes.Ldarg_2).MoveLabelsFrom(code[start]),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(KeepView), nameof(Releasing))),
                new CodeInstruction(OpCodes.Brtrue, done)
            ]);
            return code;
        }
    }
}
