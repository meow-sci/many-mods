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
    private static float2 _cursor, _hudMin, _hudMax, _listMin, _listMax;
    private static bool _menuOpen;
    internal static float2 Smaller, Larger, Selector;
    internal static readonly float2[] Rows = new float2[ChannelColors.Palette.Length];

    internal static void Reset()
    {
        Adjust.Reset();
        _preview = _last = null;
        _swapping = _menuOpen = false;
        _hudMin = _hudMax = Smaller = Larger = Selector = default;
        _pointing = false;
    }

    internal static void Shot(Gate gate, bool pink)
    {
        Adjust.OnShot();
        _last = gate;
        _lastPink = pink;
        _fired = Stopwatch.GetTimestamp();
    }

    internal static double3 Target(KittenEva kitten)
    {
        if (_last is { } shot && Stopwatch.GetElapsedTime(_fired).TotalSeconds < .23) return shot.Center;
        if (_preview is { } gate) return gate.Center;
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
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.P, false)) Mod.Equip(Mod.Owner == null);
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.O, false)) Mod.Clear();
        bool overHud = io.MousePos.X >= _hudMin.X && io.MousePos.X < _hudMax.X &&
            io.MousePos.Y >= _hudMin.Y && io.MousePos.Y < _hudMax.Y;
        bool overList = _menuOpen && io.MousePos.X >= _listMin.X && io.MousePos.X < _listMax.X &&
            io.MousePos.Y >= _listMin.Y && io.MousePos.Y < _listMax.Y;
        if (keyboard && ImGui.IsKeyPressed(ImGuiKey.G, false)) _menuOpen = false;
        if (Mod.Owner == kitten && !_menuOpen && Adjust.Input(io.MousePos, local, keyboard)) return;
        if (!keyboard) return;
        if (_menuOpen && ImGui.IsKeyPressed(ImGuiKey.Escape, false)) _menuOpen = false;
        if (Mod.Owner != kitten || Mod.Body is not { } body) return;
        if (overHud) return;
        if (_menuOpen)
        {
            if (!overList && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                _menuOpen = false;
            return;
        }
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
        if (click) Adjust.Press(id, _cursor, immediate);
        var candidate = SurfacePick.Failure != null || click ? immediate?.Resolve()?.Gate : matched ? completed : null;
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
            AdjustHud.RimIcon(draw, _cursor, 14 * scale, Mod.NextPink, shadow);
            AdjustHud.RimIcon(draw, _cursor, 13 * scale, Mod.NextPink, ink);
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
                int count = _lastPink ? 1 : 8;
                for (int i = 0; i < count; i++)
                {
                    var from = p + (q - p) * (i / (float)count);
                    var to = p + (q - p) * ((i + (_lastPink ? 1f : .68f)) / count);
                    draw.AddLine(from, to, lamp.Tint(70), 8 * scale);
                    draw.AddLine(from, to, lamp.Tint(), 2 * scale);
                }
            }
        }
        Adjust.Draw();
        if (Adjust.Open || Adjust.Active != Tool.None) return;
        var warning = Projector.Failure ?? GateViews.Problem;
        ImGui.SetNextWindowPos(ui.Pos + ui.Size * new float2(.5f, .642f), ImGuiCond.Always, new float2(.5f));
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
            ChannelMenu(ui.Pos);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, Lamp.For(Mod.Channel).Label);
            ImGui.Text(Lamp.Rim(Mod.NextPink));
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.Text(" LMB Place / drag   RMB Swap   G Adjust   Pair"u8);
            int tenths = (int)MathF.Round(Mod.SizeFor(Mod.Channel) * 10);
            Smaller = Step("-"u8, -1);
            ImGui.SameLine();
            string value = $"{tenths * 10}%";
            var slot = ImGui.GetCursorScreenPos();
            var width = ImGui.CalcTextSize("500%"u8).X;
            ImGui.GetWindowDrawList().AddText(slot + new float2((width - ImGui.CalcTextSize(value).X) / 2,
                (ImGui.GetFrameHeight() - ImGui.GetFontSize()) / 2), ImColor8.White, value);
            ImGui.Dummy(new float2(width, ImGui.GetFrameHeight()));
            Larger = Step("+"u8, 1);
            ImGui.SameLine();
            ImGui.Text(" O Clear   P Stow"u8);
            if (warning.Length > 0) ImGui.Text(warning);

            float2 Step(ReadOnlySpan<byte> label, int delta)
            {
                ImGui.SameLine();
                ImGui.BeginDisabled(tenths + delta is < 5 or > 50);
                if (ImGui.Button(label, new float2(ImGui.GetFrameHeight() * 1.35f, ImGui.GetFrameHeight())))
                    Mod.Resize(Mod.Channel, (tenths + delta) / 10f);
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

    private static void ChannelMenu(float2 origin)
    {
        float em = ImGui.GetFontSize();
        var start = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();
        float width = ImGui.CalcTextSize("Channel 0"u8).X + height + em * 3;
        Selector = start + new float2(width - height / 2, height / 2) - origin;
        var draw = ImGui.GetWindowDrawList();
        if (ImGui.Button("##channels"u8, new float2(width, height))) _menuOpen = !_menuOpen;
        var selected = Lamp.For(Mod.Channel);
        draw.AddText(start + new float2(.4f * em, (height - em) / 2), ImColor8.White, $"Channel {Mod.Channel}");
        AdjustHud.RimIcon(draw, start + new float2(width - height - em, height / 2), .46f * em, Mod.NextPink, selected.Label);
        var arrow = origin + Selector;
        float sign = _menuOpen ? -1 : 1;
        draw.AddTriangleFilled(arrow + new float2(-.27f, -.13f * sign) * em, arrow + new float2(.27f, -.13f * sign) * em,
            arrow + new float2(0, .15f * sign) * em, ImColor8.White);
        if (!_menuOpen) return;

        // Anchor the list above the bar so every channel fits in the flight viewport.
        ImGui.SetNextWindowPos(start - new float2(0, ImGui.GetStyle().WindowPadding.Y + .25f * em),
            ImGuiCond.Always, new float2(0, 1));
        ImGui.SetNextWindowSize(new float2(14 * em, 0));
        bool shown = ImGui.Begin("##FoldpawChannels"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking |
            ImGuiWindowFlags.NoNav);
        try
        {
            if (!shown) return;
            _listMin = ImGui.GetWindowPos();
            _listMax = _listMin + ImGui.GetWindowSize();
            for (int i = 0; i < ChannelColors.Palette.Length; i++)
            {
                var color = Lamp.For(i);
                var pos = ImGui.GetCursorScreenPos();
                Rows[i] = pos + new float2(3 * em, .62f * em) - origin;
                if (ImGui.Selectable($"##frequency{i}", i == Mod.Channel, ImGuiSelectableFlags.None, new float2(0, 1.25f * em)))
                {
                    _menuOpen = false;
                    Mod.Tune(i);
                }
                var list = ImGui.GetWindowDrawList();
                list.AddText(pos + new float2(.25f, .1f) * em, ImColor8.White, i.ToString());
                list.AddText(pos + new float2(2f, .1f) * em, color.Label, color.Name);
                if (!Mod.Pairs.TryGetValue(i, out var pair)) continue;
                if (pair.Pink?.Resolve() != null)
                    AdjustHud.RimIcon(list, pos + new float2(10, .62f) * em, .44f * em, true, color.Label);
                if (pair.Yellow?.Resolve() != null)
                    AdjustHud.RimIcon(list, pos + new float2(11.8f, .62f) * em, .44f * em, false, color.Label);
            }
        }
        finally { ImGui.End(); }
    }
}
