using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static partial class SiteViews
{
    private sealed class Probe : IViewportOwner;
    private static readonly Probe OtherOwner = new();

    [AgentCommand("complex.cameras", Summary = "Launch Complex camera windows, control positions and shared viewport capacity.",
        Params = ["toggle:int - open or close a zero-based shot", "clear:boolean - close all site and probe cameras",
            "reassign:int - simulate a secondary being taken back and leased by another owner"])]
    internal static string Cameras(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var args = document.RootElement;
        if (args.TryGetProperty("clear", out var clear) && clear.GetBoolean()) Clear();
        if (args.TryGetProperty("toggle", out var toggle)) Toggle(toggle.GetInt32());
        if (args.TryGetProperty("reassign", out var claim))
        {
            var view = Find(claim.GetInt32()) ?? throw new InvalidOperationException("No owned site camera.");
            ViewportRegistry.ReleaseSecondaryViewport(view.Viewport!);
            if (!ViewportRegistry.TryClaimSecondaryViewport(OtherOwner, out var other))
                throw new InvalidOperationException("No free camera.");
            other.SetName("Site camera probe");
            other.SetVisible(true);
        }

        static JsonArray Point(float2 p) => new(p.X, p.Y);
        var views = new JsonArray();
        int open = 0, capacity = 0;
        foreach (var viewport in ViewportRegistry.GameViews)
            if (viewport.Is(ViewportType.Secondary)) capacity++;
        for (int i = 0; i < Count; i++)
        {
            var view = Find(i);
            var viewport = view?.Viewport;
            if (view != null) open++;
            views.Add(new JsonObject
            {
                ["label"] = Label(i), ["open"] = view != null, ["frames"] = view?.Frames,
                ["button"] = ComplexHud.ViewChoices.TryGetValue(i, out var centre) ? Point(centre) : null,
                ["slot"] = viewport?.ShaderSlot, ["viewport"] = viewport?.Id.Value,
                ["title"] = view == null ? null : Point(view.Title), ["size"] = view == null ? null : Point(view.Size),
                ["corner"] = view == null ? null : Point(view.Corner),
                ["picture"] = view == null ? null : Point(view.Picture), ["close"] = view == null ? null : Point(view.CloseButton),
                ["yaw"] = view?.Yaw, ["pitch"] = view?.Pitch,
                ["pictureDrag"] = view == null ? null : Point(view.Picture + new float2(45, -25)),
                ["previous"] = view == null ? null : Point(view.Previous), ["next"] = view == null ? null : Point(view.Next),
                ["grip"] = view == null ? null : Point(view.Grip),
                ["resized"] = view != null && view.Size != view.InitialSize,
                ["pixels"] = viewport == null ? null : new JsonArray(viewport.Size.X, viewport.Size.Y),
                ["body"] = viewport?.BaseCamera.NearbyCelestial?.Id,
                ["lights"] = view?.Lights?.Sent, ["dishLights"] = view?.Lights?.DishLightsSent,
                ["building"] = view?.Lights?.CameraBuilding,
            });
        }
        int free = ViewportRegistry.AvailableSecondaryCount;
        return new JsonObject
        {
            ["picker"] = Point(ComplexHud.ViewsCentre), ["popup"] = ComplexHud.ViewChoices.Count != 0,
            ["arrange"] = ComplexHud.ViewChoices.Count != 0 ? Point(ComplexHud.CameraArrangeCentre) : null,
            ["resetLayout"] = ComplexHud.ViewChoices.Count != 0 ? Point(ComplexHud.CameraResetLayoutCentre) : null,
            ["layoutCount"] = Layout.Count, ["layoutOverlaps"] = Layout.OverlappingPairs,
            ["open"] = open, ["views"] = views, ["available"] = CanOpen, ["error"] = Error,
            ["capacity"] = capacity, ["free"] = free, ["other"] = capacity - open - free,
            ["otherSlot"] = ViewportRegistry.TryGetOwned(OtherOwner, out var probe) && probe.Visible
                && probe.Name == "Site camera probe" && probe.Mode == CameraMode.Orbit ? probe.ShaderSlot : null,
            ["following"] = Program.MainViewport.GetCamera().Following?.Id,
            ["control"] = Program.ControlledVehicle?.Id, ["mode"] = Program.MainViewport.Mode.ToString(),
        }.ToJsonString();
    }
}
