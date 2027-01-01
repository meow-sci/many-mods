using System.Diagnostics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Stargato;

internal static class Sight
{
    private static Gate? _preview, _last;
    private static bool _pointing, _lastSolid, _swapping;
    private static long _fired, _sampleTime;
    private static double3 _sample;
    private static float2 _cursor;

    internal static void Reset()
    {
        Adjust.Reset();
        _preview = _last = null;
        _sampleTime = 0;
        _swapping = false;
        Hud.ResetInput();
        _pointing = false;
    }

    internal static void Shot(Gate gate, bool solid)
    {
        Adjust.OnShot();
        _last = gate;
        _lastSolid = solid;
        _fired = Stopwatch.GetTimestamp();
    }

    internal static double3 Target(KittenEva kitten)
    {
        if (_last is { } shot && Stopwatch.GetElapsedTime(_fired).TotalSeconds < .23) return shot.Center;
        if (_preview is { } gate)
        {
            _sampleTime = Stopwatch.GetTimestamp();
            _sample = gate.Center;
            return _sample;
        }
        // A GPU pick can miss a frame as the pointer moves. Bridge that gap
        // for the arm only, never for the reticle or placement.
        if (_pointing && _sampleTime != 0 && Stopwatch.GetElapsedTime(_sampleTime).TotalSeconds < .08)
            return _sample;
        _sampleTime = 0;
        kitten.GetPhysicsStates().GetStatesCcf(out var pos, out _, out var facing);
        return pos + double3.UnitX.Transform(facing) * 10 - pos.Normalized() * 1.2;
    }

    internal static void Input()
    {
        _preview = null;
        _pointing = false;
        bool swap = _swapping && ImGui.IsMouseReleased(ImGuiMouseButton.Right);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Right) || ImGui.IsMouseDragging(ImGuiMouseButton.Right))
            _swapping = false;
        if (Program.ControlledVehicle is not KittenEva kitten || Program.EditorFlag ||
            Program.MainViewport.Mode == CameraMode.Map || Program.IsModalOpen())
        {
            Adjust.Reset();
            SurfacePick.Reset();
            return;
        }
        var io = ImGui.GetIO();
        var viewport = Program.MainViewport;
        var local = Cursor.ToViewportLocal(viewport, io.MousePos);
        var uv = local / viewport.GetCamera().ScreenSize;
        var completed = SurfacePick.BeginFrame(uv, out bool matched, out int shotId, out var shot);
        if (shotId != 0) Adjust.Complete(shotId, shot);
        bool keyboard = !io.WantTextInput && !io.WantCaptureKeyboard && !io.KeyCtrl && !io.KeyAlt && !io.KeySuper;
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.P, false)) Mod.ToggleEquip();
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.O, false)) Mod.Clear();
        if (Mod.Owner != kitten || Mod.Body is not { } body) return;
        if (Adjust.Input(io.MousePos, local, keyboard)) return;
        if (!keyboard) return;
        if (Program.DrawUI && ImGui.IsKeyPressed(ImGuiKey.V, false)) Options.ToggleMode();
        if (Hud.Captures(io.MousePos)) return;
        if (io.WantCaptureMouse || !CursorTarget.IsHitTestViewport(viewport) ||
            !viewport.Visible) return;
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) _swapping = true;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Right)) return;
        if (swap) Mod.Swap();
        _cursor = io.MousePos;
        if (!(local.X >= 0 && local.Y >= 0 && local.X < viewport.Width && local.Y < viewport.Height)) return;
        _pointing = true;
        bool click = ImGui.IsMouseClicked(ImGuiMouseButton.Left);
        kitten.GetPhysicsStates().GetStatesCcf(out var pos, out _, out var facing);
        // KSA's EVA solver defines body up as -Z, including when the suit is tilted.
        int id = click ? Adjust.NewShot() : 0;
        var immediate = SurfacePick.RequestPick(uv, pos, (-double3.UnitZ).Transform(facing), id);
        if (click) Adjust.Press(id, _cursor, immediate.Mount);
        var candidate = SurfacePick.Failure != null || click ? immediate.Gate : matched ? completed : null;
        if (candidate is { } aim && Mod.Separated(aim, body)) _preview = aim;
    }

    internal static void Draw()
    {
        var ui = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList(ui);
        var lamp = Lamp.For(Mod.Channel);
        var shadow = new ImColor8(15, 10, 25, 205);
        float scale = Math.Clamp(ImGui.GetFontSize() / 16, .85f, 2.5f);
        if (_pointing)
        {
            var ink = _preview.HasValue ? lamp.Label : new ImColor8(178, 180, 189, 220);
            AdjustHud.RimIcon(draw, _cursor, 14 * scale, Mod.NextSolid, shadow);
            AdjustHud.RimIcon(draw, _cursor, 13 * scale, Mod.NextSolid, ink);
            draw.AddCircleFilled(_cursor, 1.5f * scale, ink);
        }
        if (_last is { } shot && Mod.Body is { } body && Stopwatch.GetElapsedTime(_fired).TotalSeconds < .14 &&
            Projector.TryGetMuzzle(out var start))
        {
            var camera = Program.MainViewport.GetCamera();
            var eye = body.GetPositionCce(camera);
            var a = start.Transform(body.GetCcf2Cce()) - eye;
            var b = shot.Center.Transform(body.GetCcf2Cce()) - eye;
            if (double3.Dot(a, camera.GetForwardEcl()) > .01 && double3.Dot(b, camera.GetForwardEcl()) > .01)
            {
                var size = camera.FramebufferSize;
                var ratio = new float2(ui.Size.X / size.X, ui.Size.Y / size.Y);
                var p = ui.Pos + camera.EgoToScreen(a) * ratio;
                var q = ui.Pos + camera.EgoToScreen(b) * ratio;
                int count = _lastSolid ? 1 : 8;
                for (int i = 0; i < count; i++)
                {
                    var from = p + (q - p) * (i / (float)count);
                    var to = p + (q - p) * ((i + (_lastSolid ? 1f : .68f)) / count);
                    draw.AddLine(from, to, lamp.Tint(70), 8 * scale);
                    draw.AddLine(from, to, lamp.Tint(), 2 * scale);
                }
            }
        }
        Adjust.Draw();
        if (Adjust.Open || Adjust.Active != Tool.None) return;
        Hud.Draw(Projector.Failure ?? GateViews.Problem);
    }
}
