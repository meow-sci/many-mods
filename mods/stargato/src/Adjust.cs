using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using RenderCore.Input;

namespace Stargato;

internal static class Adjust
{
    private sealed class Drag(float2 origin, bool solid, Mount? mount, int shotId)
    {
        internal readonly float2 Origin = origin;
        internal readonly bool Solid = solid;
        internal readonly int ShotId = shotId;
        internal Mount? Mount = mount;
        internal Gate Start = mount?.Local ?? default;
        internal bool Moved;
        internal float Value;

        internal void Apply()
        {
            if (Mount != null) Mount.Placed = Mount.Local = Start.Rotate(Value, true);
        }
    }

    internal static GateGizmo? Gizmo { get; private set; }
    private static void ReturnToRing()
    {
        Gizmo?.Dispose();
        Gizmo = null;
        _hover = Tool.None;
    }

    private static Drag? _drag, _pending;
    private static int _serial;
    private static Mount? _target, _preferred;
    private static Mount? Partner => _target == Mod.Current?.Solid ? Mod.Current?.Dashed : Mod.Current?.Solid;
    internal static bool CanSwitch => Open && Partner?.Resolve() != null;
    internal static bool? EditingFirst => _target != null ? _target == Mod.Current?.Solid : _drag?.Solid;
    private static float2 _center;
    private static Tool _hover;
    private static double _hintUntil;
    internal static float2 Translate, Rotate, Scale, Switch;
    internal static bool Open => _target != null;
    internal static Tool Active => Gizmo?.Tool ?? (_drag == null ? Tool.None : Tool.Pivot);
    internal static float Value => Gizmo?.Value ?? _drag?.Value ?? 0;
    private static bool Enabled => Mod.Owner != null && Mod.Owner == Program.ControlledVehicle &&
        !Program.EditorFlag && Program.MainViewport.Mode != CameraMode.Map && !Program.IsModalOpen();

    internal static void Install(Harmony hooks)
    {
        hooks.Patch(AccessTools.DeclaredMethod(typeof(KittenEva), nameof(KittenEva.OnKey)),
            prefix: new HarmonyMethod(typeof(Adjust), nameof(BeforeKey)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.OnMouseButton)),
            prefix: new HarmonyMethod(typeof(Adjust), nameof(BeforeButton)));
    }

    // G normally toggles EVA supplies. Leave it alone when the projector is stowed.
    private static bool BeforeKey(KittenEva __instance, GlfwKeyEvent keyEvent, ref bool __result)
    {
        if (keyEvent.Key != GlfwKey.G || __instance != Mod.Owner || !Enabled || !Program.DrawUI ||
            (keyEvent.Mods & (GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super)) != 0 ||
            ImGui.GetIO().WantCaptureKeyboard || ImGui.GetIO().WantTextInput) return true;
        __result = true;
        return false;
    }

    // The GLFW backend has already queued the ImGui event. Don't start a fly
    // camera drag or pick a part beneath the ring. Always allow releases.
    private static bool BeforeButton(GlfwMouseButton button, GlfwButtonAction action, GlfwModifier mods)
    {
        if (action != GlfwButtonAction.Press || button != GlfwMouseButton.Left || !Enabled ||
            (mods & (GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super)) != 0) return true;
        var io = ImGui.GetIO();
        return !Open && (io.WantCaptureMouse || io.WantCaptureKeyboard || io.WantTextInput ||
            !CursorTarget.IsHitTestViewport(Program.MainViewport));
    }

    internal static void Reset()
    {
        ReturnToRing();
        _target = _preferred = null;
        _drag = _pending = null;
        _hintUntil = 0;
    }

    internal static void OnShot() => _preferred = null;

    internal static int NewShot() => ++_serial;

    internal static void Press(int id, float2 mouse, Mount? hit)
    {
        _hintUntil = 0;
        var solid = Mod.NextSolid;
        var placed = hit != null && Mod.Fire(hit) ? hit : null;
        _drag = new(mouse, solid, placed, id);
        _pending = SurfacePick.Failure == null ? _drag : null;
    }

    // A depth-only rock may precede the terrain found on mouse-down. Rebase
    // the same drag, even if the player already released the button.
    internal static void Complete(int id, Mount? hit)
    {
        if (_pending is not { } drag || drag.ShotId != id) return;
        _pending = null;
        if (hit == null) return;
        if (drag.Mount is { } mount)
        {
            if ((drag.Solid ? Mod.Current?.Solid : Mod.Current?.Dashed) != mount ||
                hit.Resolve() is not { } surface || surface.Body != Mod.Body) return;
            var other = (drag.Solid ? Mod.Current?.Dashed : Mod.Current?.Solid)?.Resolve();
            if (other?.Body == surface.Body && !Placement.Separated(surface.Gate, other.Value.Gate)) return;
            mount.Refine(hit);
        }
        else
        {
            if (drag.Solid != Mod.NextSolid || !Mod.Fire(hit)) return;
            drag.Mount = hit;
        }
        drag.Start = drag.Mount.Local;
        drag.Apply();
    }

    private static Mount? Select(float2 local)
    {
        if (Mod.Current is not { } pair || Mod.Body is not { } body) return null;
        // A just-closed channel list can leave the cursor on a stock HUD
        // widget. G still selects the active channel, without picking through UI.
        if (!ImGui.GetIO().WantCaptureMouse && Pointed(pair, body, local) is { } hit) return hit;
        if (_preferred != null && (_preferred == pair.Solid || _preferred == pair.Dashed) &&
            _preferred.Resolve() != null) return _preferred;
        if (pair.LastShot != null && (pair.LastShot == pair.Solid || pair.LastShot == pair.Dashed) &&
            pair.LastShot.Resolve()?.Body == body) return pair.LastShot;
        var solid = pair.Solid?.Resolve();
        var dashed = pair.Dashed?.Resolve();
        if (solid?.Body == body) return pair.Solid;
        if (dashed?.Body == body) return pair.Dashed;
        // The active channel may have both ends on another planet.
        return solid.HasValue ? pair.Solid : dashed.HasValue ? pair.Dashed : null;
    }

    private static Mount? Pointed(PortalPair pair, Celestial body, float2 local)
    {
        var camera = Program.MainViewport.GetCamera();
        var ray = camera.ScreenToEgoRay(local);
        var rotation = body.GetCce2Ccf();
        var eye = (body.GetPositionCce(camera) + ray.Origin).Transform(rotation);
        var dir = ray.Direction.Transform(rotation);
        Mount? best = null;
        double range = double.PositiveInfinity;
        void Test(Mount? mount)
        {
            if (mount?.Resolve() is not { } surface || surface.Body != body) return;
            var g = surface.Gate;
            double t = -g.Depth(eye) / double3.Dot(dir, g.Normal);
            if (!(t > 0 && t < range) || !g.Contains(eye + dir * t - g.Center)) return;
            best = mount;
            range = t;
        }
        Test(pair.Solid);
        Test(pair.Dashed);
        return best;
    }

    internal static bool Input(float2 mouse, float2 local, bool keyboard)
    {
        if (Open && !Program.DrawUI) Reset();
        if (keyboard && (Open || _drag != null) && ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            if (_drag is { Mount: { } target } drag) target.Placed = target.Local = drag.Start;
            Gizmo?.Cancel();
            if (Open) ReturnToRing();
            else Reset();
            return true;
        }
        if (keyboard && Open && ImGui.IsKeyPressed(ImGuiKey.G, false))
        {
            ReturnToRing();
            _hintUntil = 0;
            _target = null;
            return true;
        }
        if (_drag is { } d)
        {
            // Fit a full stroke even near a screen edge. A tiny dead zone keeps
            // a quick click flat. Horizontal travel has no effect.
            var ui = ImGui.GetMainViewport();
            float dy = d.Origin.Y - mouse.Y;
            if (ImGui.IsMousePosValid() && float.IsFinite(dy))
            {
                float room = dy >= 0 ? d.Origin.Y - ui.Pos.Y : ui.Pos.Y + ui.Size.Y - d.Origin.Y;
                float span = Math.Clamp(room - 5, 32, Math.Clamp(ImGui.GetFontSize() * 12, 150, 300));
                d.Value = Gate.Snap(dy * 180 / span);
                d.Moved |= d.Value != 0;
                d.Apply();
            }
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) _drag = null;
            return true;
        }
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.G, false))
        {
            if (Program.DrawUI && ImGui.IsMousePosValid())
            {
                _target = Select(local);
                _hintUntil = _target == null ? ImGui.GetTime() + 1.6 : 0;
                _center = AdjustHud.ClampCenter(mouse);
                _hover = Tool.None;
            }
            return true;
        }
        if (_target == null) return false;
        if (Gizmo != null)
        {
            if (!Gizmo.Update(local)) ReturnToRing();
            return true;
        }
        _hover = AdjustHud.Hit(_center, mouse);
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _hintUntil = 0;
            if (_hover == Tool.Switch)
            {
                // Switching edits neither the firing order nor the last-shot record.
                if (CanSwitch) _target = _preferred = Partner;
                return true;
            }
            if (_hover != Tool.None)
            {
                _pending = null;
                _preferred = _target;
                if (_target.Resolve() is { } surface && surface.Body == Mod.Body)
                {
                    var camera = Program.MainViewport.GetCamera();
                    var point = surface.Gate.Center.Transform(surface.Body.GetCcf2Cce()) - surface.Body.GetPositionCce(camera);
                    var screen = camera.EgoToScreen(point);
                    if (screen.X >= 0 && screen.Y >= 0 && screen.X < camera.ScreenSize.X && screen.Y < camera.ScreenSize.Y)
                    {
                        Gizmo = new(_target, _hover);
                        return true;
                    }
                }
                _hintUntil = ImGui.GetTime() + 1.6;
            }
        }
        return true;
    }

    internal static void Draw()
    {
        using var zone = Performance.Measure(Performance.Cpu.Editor);
        bool hint = ImGui.GetTime() < _hintUntil;
        if (!Open && hint)
            ImGui.SetTooltip($"No live gates on channel {Mod.Channel} ({Lamp.For(Mod.Channel).Name}).");
        if (Gizmo != null)
        {
            AdjustHud.Guide(Gizmo, _target == Mod.Current?.Solid);
            return;
        }
        if (_target != null)
        {
            _center = AdjustHud.ClampCenter(_center);
            var origin = ImGui.GetMainViewport().Pos;
            Translate = AdjustHud.Button(_center, Tool.Translate) - origin;
            Rotate = AdjustHud.Button(_center, Tool.Rotate) - origin;
            Scale = AdjustHud.Button(_center, Tool.Scale) - origin;
            Switch = AdjustHud.Button(_center, Tool.Switch) - origin;
            AdjustHud.Ring(_center, _hover, _target == Mod.Current?.Solid, CanSwitch, Options.Transparency, hint);
        }
        if (_drag is { Mount: not null, Moved: true } d)
            AdjustHud.PivotGauge(d.Origin, d.Value, Lamp.For(Mod.Channel));
    }
}
