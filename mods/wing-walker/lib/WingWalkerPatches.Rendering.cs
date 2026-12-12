using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;

namespace MeowSci.WingWalkerLib;

public static partial class WingWalkerPatches
{
    // ClearBuckets is shared by main, secondary and editor render passes. Submitting here
    // keeps native character resources in the correct viewport's current immediate buckets.
    private static void AfterClearBuckets(SuperMeshRenderSystem __instance, IViewport __0)
    {
        if (!IsApplied || !ReferenceEquals(__instance, Program.Instance.SuperMeshRenderSystem)
            || !ReferenceEquals(__0, Program.RenderedViewport) || !__0.Visible
            || __0.Is(ViewportType.CharacterPortrait)) return;
        try
        {
            int frame = Program.Instance.ResourceFrameIndex;
            double dt = Program.GetPlayerDeltaTime();
            VehicleEditor? editor = Program.Editor;
            if (editor != null)
            {
                double4x4 matrix = editor.EditingSpace.GetMatrixAsmb2Ego(__0.GetCamera());
                var visited = new HashSet<PartTree>();
                // The vessel probe has no target while the editor is open (VesselReflectionProbe.Update),
                // so native editor part trees also compose without the probe bit.
                DrawEditorTree(editor.EditingSpace.Parts, visited, __0, frame, dt, in matrix);
                foreach (PartTree tree in editor.UnattachedPartTrees)
                    DrawEditorTree(tree, visited, __0, frame, dt, in matrix);
                return;
            }
            ReadOnlySpan<Vehicle> vehicles = Program.VehiclesInFrame;
            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle vehicle = vehicles[i];
                // Stock submits the controlled craft after this callback; drawing it here too
                // would double-submit crew. A null controlled craft still draws all other seats.
                if (vehicle.IsDisposed || ReferenceEquals(vehicle, Program.ControlledVehicle)
                    || vehicle.Parts.IsDisposed) continue;
                if (ExcludedFromReflectionProbe(__0, vehicle))
                {
                    WingWalkerStats.Add(ref WingWalkerStats.ProbeFaceSkips);
                    continue;
                }
                if (!vehicle.IsLargeEnoughToRender(__0.GetCamera())) continue;
                double4x4 matrix = vehicle.GetMatrixAsmb2Ego(__0.GetCamera());
                // Same flag native Vehicle.UpdateSeatedCrewRenderData and PartTree.UpdateRenderData
                // pass, so a rider shares its chair's vessel cubemap (KSA 6016).
                bool receivesProbe = Program.ReceivesVesselReflectionProbe(__0, vehicle);
                DrawSeats(vehicle.Parts, __0, frame, dt, in matrix, receivesProbe);
            }
        }
        catch (Exception ex) { LogRenderError(ex); }
    }

    private static void DrawEditorTree(PartTree? tree, HashSet<PartTree> visited, IViewport viewport,
        int frame, double dt, in double4x4 matrix)
    {
        if (tree != null && !tree.IsDisposed && visited.Add(tree))
            DrawSeats(tree, viewport, frame, dt, in matrix, receivesProbe: false);
    }

    // KSA 6016 renders six ReflectionProbe viewports around the vessel the main camera follows and
    // leaves that vessel out of them (private Program.ExcludedFromViewport -> VesselReflectionProbe
    // .Excludes). A visible probe face always has its camera following the probe target, so the
    // public camera state reproduces the rule without reflection.
    private static bool ExcludedFromReflectionProbe(IViewport viewport, Vehicle vehicle) =>
        viewport.Is(ViewportType.ReflectionProbe) && ReferenceEquals(viewport.GetCamera().Following, vehicle);

    private static void DrawSeats(PartTree tree, IViewport viewport, int frame, double dt, in double4x4 matrix,
        bool receivesProbe)
    {
        Span<IVASeat> seats = tree.Modules.Get<IVASeat>();
        for (int i = 0; i < seats.Length; i++)
        {
            IVASeat seat = seats[i];
            if (!ExternalCrewParts.IsExternal(seat)) continue;
            // Unassigned seats must also run: native code releases their former occupant's avatar.
            if (Program.Editor != null) WingWalkerStats.Add(ref WingWalkerStats.EditorSeatSubmits);
            else WingWalkerStats.Add(ref WingWalkerStats.FlightSeatSubmits);
            if (receivesProbe) WingWalkerStats.Add(ref WingWalkerStats.ProbeSeatSubmits);
            try { seat.UpdateSeatedRenderable(viewport, frame, dt, in matrix, receivesProbe); }
            catch (Exception ex) { LogRenderError(ex); }
        }
    }

    private static void LogRenderError(Exception error)
    {
        if (_renderErrorLogged) return;
        _renderErrorLogged = true;
        LastError = error.Message;
        Console.WriteLine($"wing-walker: crew rendering failed: {error}");
    }
}
