using System;
using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

/// <summary>
/// Context controls and kitten hints on the site's interactables (docs/complex/integration.md, "Pointing and menus"):
/// <list type="bullet">
/// <item>A right click without a drag, not over a window and not on something the game picks (a part, a body, an orbit
/// point): a ray from the camera through the pointer, in the site frame, against scene.json's boxes and cylinders (the
/// platform's box rides the platform), nearest first within <see cref="Reach"/>. A hit opens a small console-style menu
/// at the pointer.</item>
/// <item>A controlled kitten within <see cref="HintReach"/> of one sees a one-line hint at the bottom of the screen; F
/// opens the same menu.</item>
/// <item>The Launch Complex HUD's Dish button opens Parkes' menu from anywhere in flight.</item>
/// </list>
/// Drawn after the game's interface each frame (<see cref="LaunchComplexSystem.DrawWindow"/>). Main thread.
/// </summary>
internal static class SiteMenus
{
    public const float Reach = 400;
    public const double HintReach = 3;
    public const string Signature = "PSSPS";
    internal const string DishId = "dish";

    private static RayShape[] _shapes = [];
    private static string[] _ids = [];
    private static readonly string[] GoButton = ["Go"];
    private static string? _open;
    private static string? _hintLabel, _menuLabel;
    private static string _menuTitle = "", _visitId = "";
    private static float2 _openAt, _pressAt;
    private static bool _placeMenu;
    private static int _dishLayout = -1;
    private static readonly ConsoleWindowFit Fit = new() { MinHeightEm = 6f };

    /// <summary>The interactable whose menu is open, or null.</summary>
    public static string? OpenId => _open;

    /// <summary>The hint line shown now, or null.</summary>
    public static string? Hint => _hintLabel == null ? null : $"F  {_hintLabel}";

    /// <summary>The interactable the hint is about.</summary>
    public static string? HintId { get; private set; }

    /// <summary>What the last right click hit ("platform", "nothing", "a window"...).</summary>
    public static string? LastPick { get; private set; }

    public static void Open(string id, float2 at)
    {
        _open = id;
        _visitId = "menu-visit-" + id;
        _openAt = at;
        _placeMenu = true;
        Fit.Request();
    }

    public static void Close() => _open = null;

    /// <summary>The interactables where they stand now (the platform's at its drawn place), in scene.json's order.</summary>
    public static ReadOnlySpan<RayShape> Shapes(LaunchComplexSystem system, SiteFrame site)
    {
        var list = system.Scene?.Interactables;
        if (list == null) return [];
        if (_shapes.Length != list.Count)
        {
            _shapes = new RayShape[list.Count];
            _ids = new string[list.Count];
        }
        PlatformPose? platform = Drawing.ComplexOptions.Draw ? Drawing.SiteRenderer.Current?.MainPlatformPose : null;
        if (platform == null && system.Run != null && system.Moving != null)
            platform = Platform.PlatformCarrier.DrawnPose(system, site, Program.MainViewport.GetCamera()).Pose;
        for (int i = 0; i < list.Count; i++)
        {
            var it = list[i];
            _ids[i] = it.Id;
            var centre = it.Position;
            float yaw = it.Yaw;
            if (it.Moves == "platform" && system.Moving is { } moving && platform is { } pose)
            {
                moving.Platform(pose, it.Position, it.Yaw, it.Position, out double x, out double y, out double z, out double turned);
                centre = new Vector3((float)x, (float)y, (float)z);
                yaw = (float)turned;
            }
            // A cart's box at its bay means nothing once the carts are vehicles: their own parts answer right clicks.
            var size = it.Action == "cart" && Carts.CartFleet.Problem == null && Carts.CartFleet.PlacedIds.Count > 0 ? System.Numerics.Vector3.Zero : it.Size;
            _shapes[i] = new RayShape(it.Shape, centre, size, yaw);
        }
        return _shapes;
    }

    public static string IdOf(int index) => _ids[index];

    /// <summary>Metres to the site collider that hid the last picked interactable, or null.</summary>
    public static float? LastBlockedAt { get; private set; }

    internal static SceneInteractable? Item(LaunchComplexSystem system, string id)
    {
        if (system.Scene?.Interactables is { } items)
            for (int i = 0; i < items.Count; i++)
                if (items[i].Id == id) return items[i];
        return null;
    }

    /// <summary>What a right click at <paramref name="pointer"/> (window pixels) picks: the interactable's id, or null.</summary>
    public static string? Pick(LaunchComplexSystem system, SiteFrame site, float2 pointer)
    {
        var camera = Program.GetMainCamera();
        var ray = camera.ScreenToEgoRay(pointer);
        double3 origin = site.FromEgo(ray.Origin, camera);
        double3 dir = site.DirectionFromCcf(ray.Direction.Transform(site.Body.GetCce2Ccf()));
        var shapes = Shapes(system, site);
        int hit = SiteRay.Nearest(shapes, [], new Vector3((float)origin.X, (float)origin.Y, (float)origin.Z),
            Vector3.Normalize(new Vector3((float)dir.X, (float)dir.Y, (float)dir.Z)), Reach, out float distance);
        LastBlockedAt = null;
        if (hit < 0) return null;
        // A wall, floor or roof of the site's colliders in front of it hides it (only where a simulation runs: near a craft or kitten).
        if (Physics.SitePhysicsPatches.NearestOurs(site.ToCcf(origin), site.DirectionToCcf(dir).Normalized(), distance - 0.05f) is float wall)
        {
            LastBlockedAt = wall;
            return null;
        }
        return _ids[hit];
    }

    /// <summary>Where an interactable's centre is on the screen (window pixels), for tests that point at it.</summary>
    public static float2? ScreenOf(LaunchComplexSystem system, SiteFrame site, string id)
    {
        var shapes = Shapes(system, site);
        for (int i = 0; i < shapes.Length; i++)
        {
            if (_ids[i] != id) continue;
            var c = shapes[i].Centre;
            var camera = Program.GetMainCamera();
            return camera.EclToScreen(site.ToEcl(new double3(c.X, c.Y, c.Z)));
        }
        return null;
    }

    /// <summary>Each frame, after the game's interface: right clicks, the hint, the open menu.</summary>
    public static void Draw(LaunchComplexSystem system)
    {
        if (!system.TryGetSite(out SiteFrame site) || system.Scene == null || Program.Editor != null)
        {
            _hintLabel = null;
            _open = null;
            return;
        }
        var io = ImGui.GetIO();
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) _pressAt = ImGui.GetMousePos();
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            var at = ImGui.GetMousePos();
            float dx = at.X - _pressAt.X, dy = at.Y - _pressAt.Y;
            if (io.WantCaptureMouse) LastPick = "a window";
            else if (dx * dx + dy * dy > 36) LastPick = "a drag";
            else if (CursorTarget.Current is { } picked && picked is not Celestial) LastPick = "the game's own";
            else if (Pick(system, site, at) is { } id)
            {
                LastPick = id;
                Open(id, at);
            }
            else LastPick = LastBlockedAt != null ? "hidden by a wall" : "nothing";
        }
        DrawHint(system, site, io);
        DrawMenu(system);
    }

    private static void DrawHint(LaunchComplexSystem system, SiteFrame site, ImGuiIOPtr io)
    {
        _hintLabel = null;
        HintId = null;
        if (Program.ControlledVehicle is not KittenEva kitten || !ReferenceEquals(kitten.Parent, site.Body)) return;
        var p = SiteProbe.Position(kitten, site);
        var point = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        var shapes = Shapes(system, site);
        double best = HintReach;
        int nearest = -1;
        for (int i = 0; i < shapes.Length; i++)
        {
            double d = Distance(shapes[i], point);
            if (d <= best)
            {
                best = d;
                nearest = i;
            }
        }
        if (nearest < 0) return;
        HintId = _ids[nearest];
        _hintLabel = system.Scene!.Interactables[nearest].Label;
        if (!io.WantCaptureKeyboard && ImGui.IsKeyPressed(ImGuiKey.F, false) && _open != HintId)
            Open(HintId, new float2(io.DisplaySize.X * 0.5f, io.DisplaySize.Y * 0.6f));
        ImGui.SetNextWindowPos(new float2(io.DisplaySize.X * 0.5f, io.DisplaySize.Y - 90), ImGuiCond.Always, new float2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(0.6f);
        if (ImGui.Begin("##ooo-launch-complex-complex-hint"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize
                | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav))
            ImGui.Text($"F  {_hintLabel}");
        ImGui.End();
    }

    /// <summary>Metres from a point to a shape (0 inside).</summary>
    private static double Distance(in RayShape shape, Vector3 point)
    {
        var d = point - shape.Centre;
        float c = MathF.Cos(-shape.Yaw), s = MathF.Sin(-shape.Yaw);
        float x = c * d.X - s * d.Y, y = s * d.X + c * d.Y, z = d.Z;
        var h = shape.Size / 2;
        if (shape.Kind == RayShapeKind.Cylinder)
        {
            double r = Math.Max(0, Math.Sqrt(x * x + y * y) - h.X);
            double dz = Math.Max(0, Math.Abs(z) - h.Z);
            return Math.Sqrt(r * r + dz * dz);
        }
        double ox = Math.Max(0, Math.Abs(x) - h.X), oy = Math.Max(0, Math.Abs(y) - h.Y), oz = Math.Max(0, Math.Abs(z) - h.Z);
        return Math.Sqrt(ox * ox + oy * oy + oz * oz);
    }

    private static void DrawMenu(LaunchComplexSystem system)
    {
        if (_open is not { } id) return;
        var item = Item(system, id);
        string label = item?.Label ?? id;
        if (_menuLabel != label)
        {
            _menuLabel = label;
            _menuTitle = label.ToUpperInvariant();
        }
        bool open = true;
        if (_placeMenu)
        {
            ImGui.SetNextWindowPos(_openAt, ImGuiCond.Always);
            _placeMenu = false;
        }
        var (size, condition) = Fit.Next(ConsoleUi.InitialSize(24, 10));
        if (!ConsoleStyle.BeginWindow("ooo-launch-complex-complex-menu", _menuTitle, Signature, ref open, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
        {
            if (!open) _open = null;
            return;
        }
        try
        {
            Fit.MeasureWindow();
            ConsoleStyle.BeginBody("ooo-launch-complex-complex-menu-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                // What it does comes from its action in the scene file, never from its id.
                switch (item?.Action)
                {
                    case "platform":
                        ComplexPanels.Platform(system);
                        break;
                    case "open-editor":
                        ComplexPanels.Editor(system);
                        break;
                    case "dish":
                        int layout = ComplexPanels.Dish(system);
                        if (layout != _dishLayout)
                        {
                            _dishLayout = layout;
                            Fit.Request();
                        }
                        break;
                    case "visit" when item.Place is { } place:
                        var places = system.Scene!.Places;
                        string title = place;
                        for (int i = 0; i < places.Count; i++)
                            if (places[i].Id == place) { title = places[i].Title; break; }
                        if (ConsoleUi.ActionRow(title, "", _visitId, GoButton) == 0)
                        {
                            ComplexWindow.RequestVisit(place);
                        }
                        break;
                    case "cart":
                        ConsoleUi.Hint(Carts.CartFleet.Problem ?? item.Text ?? "A golf cart: walk up to it and press the board key, or right click it and Drive.");
                        break;
                    default:
                        ConsoleUi.Hint(item?.Text ?? "Nothing to do here yet.");
                        break;
                }
                if (item?.Text != null && item.Action is "platform" or "open-editor" or "dish" or "visit") ConsoleUi.Hint(item.Text);
                Fit.MeasureBody();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            ComplexPanels.Footer();
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) _open = null;
    }
}
