using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class AgentCommands
{
    private sealed class CameraProbe : IViewportOwner;
    private static readonly CameraProbe OtherCamera = new();
    internal static void ReleaseCameraProbe() => ViewportRegistry.ReleaseSecondaryViewport(OtherCamera);

    [AgentCommand("rover.cameras", Summary = "Inspect the HUD camera button, view toggles, leases and mounted views.",
        Params = ["toggle:int - press a zero-based view toggle after opening the popup",
            "reassign:int - simulate KSA reclaiming one of this rover's cameras and giving it to a different owner",
            "release:bool - return the test owner's camera"])]
    internal static string CamerasCommand(string parameters)
    {
        using var p = Parse(parameters);
        if (p.RootElement.TryGetProperty("release", out var release) && release.GetBoolean()) ReleaseCameraProbe();
        var views = RoverViews.Choices;
        if (p.RootElement.TryGetProperty("toggle", out var toggle)) RoverViews.Toggle(views[toggle.GetInt32()]);
        if (p.RootElement.TryGetProperty("reassign", out var claim))
        {
            var view = views[claim.GetInt32()];
            if (view.Viewport is not { } old || !view.Owns(old)) throw new InvalidOperationException("No owned camera");
            ViewportRegistry.ReleaseSecondaryViewport(old);
            if (!ViewportRegistry.TryClaimSecondaryViewport(OtherCamera, out var other)) throw new InvalidOperationException("No free camera");
            other.SetName("Shared camera probe");
            other.SetVisible(true);
        }

        var cameras = new JsonArray();
        foreach (var view in views)
        {
            var (direction, _) = view.Mount.Look(view.Yaw, view.Pitch);
            var viewport = view.Viewport;
            cameras.Add(new JsonObject
            {
                ["label"] = view.Mount.Label, ["suspension"] = view.Mount.Suspension, ["button"] = Point(view.Button),
                ["open"] = viewport != null && view.Owns(viewport), ["frames"] = view.Frames,
                ["eye"] = Vec(view.Mount.Eye, 5), ["direction"] = Vec(direction, 5),
                ["yaw"] = Round(view.Yaw, 3), ["pitch"] = Round(view.Pitch, 3),
                ["picture"] = Point(view.Picture), ["close"] = Point(view.CloseButton), ["grip"] = Point(view.Grip),
                ["resizeGrow"] = Point(view.Grip + new float2(80, 50)),
                ["resizedMinWidth"] = view.Size.X + 40,
                ["previous"] = Point(view.PreviousView), ["next"] = Point(view.NextView),
                ["title"] = Point(view.Title), ["size"] = Point(view.Size),
                ["corner"] = Point(view.Corner),
                ["pixels"] = viewport == null ? null : new JsonArray(viewport.Size.X, viewport.Size.Y),
                ["slot"] = viewport?.ShaderSlot,
            });
        }

        return new JsonObject
        {
            ["eye"] = Point(RoverViews.EyeCentre), ["popup"] = RoverViews.PopupVisible,
            ["size"] = Point(RoverViews.PopupSize), ["error"] = RoverViews.Error,
            ["arrange"] = RoverViews.PopupVisible ? Point(RoverViews.ArrangeCentre) : null,
            ["resetLayout"] = RoverViews.PopupVisible ? Point(RoverViews.ResetLayoutCentre) : null,
            ["layoutCount"] = RoverViews.Layout.Count, ["layoutOverlaps"] = RoverViews.Layout.OverlappingPairs,
            ["free"] = ViewportRegistry.AvailableSecondaryCount, ["views"] = cameras,
            ["open"] = views.Count(v => v.Viewport is { } viewport && v.Owns(viewport)),
            ["wheels"] = views.Count(v => !v.Mount.Suspension), ["suspensions"] = views.Count(v => v.Mount.Suspension),
            ["otherSlot"] = ViewportRegistry.TryGetOwned(OtherCamera, out var otherView) && otherView.Visible
                && otherView.Name == "Shared camera probe" && otherView.Mode == CameraMode.Orbit ? otherView.ShaderSlot : null,
            ["faults"] = RoverControl.Faults, ["lastFault"] = RoverControl.LastFault,
        }.ToJsonString();
    }
}
