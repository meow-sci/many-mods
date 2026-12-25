using System.Diagnostics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Sight
{
    private static Gate? _preview, _last;
    private static bool _pointing, _lastPink, _swapping;
    private static long _fired;
    private static float2 _cursor, _hudMin, _hudMax;
    internal static float2 Smaller, Larger;

    internal static void Reset()
    {
        _preview = _last = null;
        _swapping = false;
        _hudMin = _hudMax = Smaller = Larger = default;
        _pointing = false;
    }

    internal static void Shot(Gate gate, bool pink)
    {
        _last = gate;
        _lastPink = pink;
        _fired = Stopwatch.GetTimestamp();
    }

    internal static double3 Target(KittenEva kitten)
    {
        if (_last is { } shot && Stopwatch.GetElapsedTime(_fired).TotalSeconds < .23) return shot.Center - shot.Up * .4;
        if (_preview is { } gate) return gate.Center - gate.Up * .4;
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
            SurfacePick.Reset();
            return;
        }
        var io = ImGui.GetIO();
        var viewport = Program.MainViewport;
        var local = Cursor.ToViewportLocal(viewport, io.MousePos);
        var uv = local / viewport.GetCamera().ScreenSize;
        var completed = SurfacePick.BeginFrame(uv, out bool matched);
        if (io.WantTextInput || io.WantCaptureKeyboard) return;
        if (io.KeyCtrl || io.KeyAlt || io.KeySuper) return;
        if (ImGui.IsKeyPressed(ImGuiKey.P, false)) Mod.Equip(Mod.Owner == null);
        if (ImGui.IsKeyPressed(ImGuiKey.O, false)) Mod.Clear();
        if (Mod.Owner != kitten || Mod.Body is not { } body) return;
        if (io.MousePos.X >= _hudMin.X && io.MousePos.X < _hudMax.X &&
            io.MousePos.Y >= _hudMin.Y && io.MousePos.Y < _hudMax.Y) return;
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
        bool queued = SurfacePick.RequestPick(uv, pos, (-double3.UnitZ).Transform(facing), click);
        Gate? candidate = completed;
        if (!queued)
        {
            var camera = viewport.GetCamera();
            var ray = camera.ScreenToEgoRay(local);
            var ccf = body.GetCce2Ccf();
            var eye = (body.GetPositionCce(camera) + ray.Origin).Transform(ccf);
            candidate = Placement.Aim(body, pos, eye, ray.Direction.Transform(ccf));
        }
        else if (!matched) return;
        if (candidate == null || !Mod.Separated(candidate.Value, body)) return;
        _preview = candidate;
        if (!queued && click) Mod.Fire(candidate.Value);
    }

    internal static void Draw()
    {
        var ui = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList(ui);
        static ImColor8 Tint(bool pink, byte a = 255) => pink ? new(255, 27, 140, a) : new(255, 223, 12, a);
        var shadow = new ImColor8(15, 10, 25, 205);
        float scale = Math.Clamp(ImGui.GetFontSize() / 16, .85f, 2.5f);
        if (_pointing)
        {
            var ink = _preview.HasValue ? Tint(Mod.NextPink) : new ImColor8(178, 180, 189, 220);
            for (int i = 0; i < 4; ++i)
            {
                var sign = new float2(i % 2 == 0 ? 1 : -1, i < 2 ? 1 : -1);
                var tip = _cursor + new float2(10, 14) * scale * sign;
                for (int axis = 0; axis < 2; ++axis)
                {
                    var v = axis == 0 ? new float2(6, 0) : new float2(0, 7);
                    draw.AddLine(tip, tip - v * scale * sign, shadow, 4 * scale);
                    draw.AddLine(tip, tip - v * scale * sign, ink, 2 * scale);
                }
            }
        }
        if (_last is { } shot && Mod.Body is { } body && Stopwatch.GetElapsedTime(_fired).TotalSeconds < .14 &&
            Projector.TryGetMuzzle(out var start))
        {
            var camera = Program.MainViewport.GetCamera();
            var eye = body.GetPositionCce(camera);
            var a = start.Transform(body.GetCcf2Cce()) - eye;
            var b = (shot.Center - shot.Up * .4).Transform(body.GetCcf2Cce()) - eye;
            if (double3.Dot(a, camera.GetForwardEcl()) > .01 && double3.Dot(b, camera.GetForwardEcl()) > .01)
            {
                var size = camera.FramebufferSize;
                var ratio = new float2(ui.Size.X / size.X, ui.Size.Y / size.Y);
                var p = ui.Pos + camera.EgoToScreen(a) * ratio;
                var q = ui.Pos + camera.EgoToScreen(b) * ratio;
                draw.AddLine(p, q, Tint(_lastPink, 70), 8 * scale);
                draw.AddLine(p, q, Tint(_lastPink), 2 * scale);
            }
        }
        var owner = Mod.Owner!.Id;
        var warning = Projector.Failure ?? GateViews.Problem;
        ImGui.SetNextWindowPos(ui.Pos + ui.Size * new float2(.5f, .673f), ImGuiCond.Always, new float2(.5f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, shadow);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 7 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4 * scale);
        bool shown = ImGui.Begin("##FoldpawControls"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking |
            ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav);
        try
        {
            if (!shown) return;
            _hudMin = ImGui.GetWindowPos();
            _hudMax = _hudMin + ImGui.GetWindowSize();
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, Tint(Mod.NextPink));
            ImGui.Text(Mod.NextPink ? "PINK"u8 : "YELLOW"u8);
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.Text("  LMB  Fire    RMB  Swap     Size"u8);
            int tenths = (int)MathF.Round(Mod.SizeFor(owner) * 10);
            Smaller = Step("-"u8, -1);
            ImGui.SameLine();
            string value = $"{tenths * 10}%";
            var slot = ImGui.GetCursorScreenPos();
            var width = ImGui.CalcTextSize("400%"u8).X;
            ImGui.GetWindowDrawList().AddText(slot + new float2((width - ImGui.CalcTextSize(value).X) / 2,
                (ImGui.GetFrameHeight() - ImGui.GetFontSize()) / 2), ImColor8.White, value);
            ImGui.Dummy(new float2(width, ImGui.GetFrameHeight()));
            Larger = Step("+"u8, 1);
            ImGui.SameLine();
            ImGui.Text("  O  Clear    P  Stow"u8);
            if (warning.Length > 0) ImGui.Text(warning);

            float2 Step(ReadOnlySpan<byte> label, int delta)
            {
                ImGui.SameLine();
                ImGui.BeginDisabled(tenths + delta is < 5 or > 40);
                if (ImGui.Button(label, new float2(ImGui.GetFrameHeight() * 1.35f, ImGui.GetFrameHeight())))
                    Mod.Resize(owner, (tenths + delta) / 10f);
                ImGui.EndDisabled();
                return (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - ui.Pos;
            }
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(2);
            ImGui.PopStyleColor();
        }
    }
}
