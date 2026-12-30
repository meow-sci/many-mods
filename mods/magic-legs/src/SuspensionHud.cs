using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.MagicLegs.Physics;
using Menu = MeowSci.ModsMenu.ModsMenu;
using static MeowSci.MagicLegs.HudStyle;

namespace MeowSci.MagicLegs;

internal static partial class Gear
{
    [HarmonyPostfix, HarmonyPatch(typeof(KSA.Program), "OnDrawUiViewports")]
    private static void DrawHud()
    {
        try { Hud.Draw(); }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    private static class Hud
    {
        private static readonly ImColor8 Panel = new(3, 7, 11, 206), Red = new(255, 148, 124, 255);
        private static readonly ImColor8 SpringColor = new(124, 235, 108, 255), DamperColor = new(94, 163, 255, 255);
        private static readonly ImColor8 SpringDim = new(124, 235, 108, 130), DamperDim = new(94, 163, 255, 130);
        private static readonly HudHandles Handles = new();
        private static readonly List<(Part Part, Leg Leg)> Items = [];
        private static readonly List<float2> Points = [];
        private static Vehicle? _previous;
        private static Lean _lean;
        private static bool _vertical;
        private static int _hover;
        private static uint? _selected;
        private static float2 _select, _firstMarker, _resetLeg, _compression, _rebound;
        private static float2 _spring, _damping, _firstSpring, _firstDamping, _reset;
        private static long _frames;
        private static float _em, _width;
        private static float2 _pos, _viewport;
        private const float RowHeight = 2.07f;
        private static float2 At(float x, float y) => _pos + new float2(x, y) * _em;

        private static object Point(float2 p) => new { p.X, p.Y };
        private static object Center(Vector4 r) => Point(new float2(r.X + r.Z, r.Y + r.W) * .5f - _viewport);
        internal static object State() => new
        {
            enabled = Mod.HudEnabled, frames = _frames, vehicle = _previous?.Id,
            visible = Mod.HudEnabled && KSA.Program.DrawUI && _previous != null && _previous == KSA.Program.ControlledVehicle,
            selected = _selected, select = Point(_select), marker = Point(_firstMarker), resetLeg = Point(_resetLeg),
            compression = Point(_compression), rebound = Point(_rebound), hover = _hover,
            tilt = _lean, validTilt = _vertical, layout = Handles.Layout,
            move = Point(Handles.MoveGrip), resize = Point(Handles.ResizeGrip), corner = Point(Handles.Corner),
            size = Point(Handles.Size), spring = Point(_spring), damping = Point(_damping),
            firstSpring = Point(_firstSpring), firstDamping = Point(_firstDamping), reset = Point(_reset),
            mods = Center(Menu.ModsHeader), menu = Center(Menu.ModHeader),
            settingsItem = Point(Mod.SettingsPoint), hudItem = Point(Mod.HudPoint), menuOpen = Menu.LastFrameOpen
        };

        internal static void Draw()
        {
            Items.Clear();
            Points.Clear();
            _hover = -1;
            _resetLeg = _compression = _rebound = default;
            var v = KSA.Program.ControlledVehicle;
            var view = ImGui.GetMainViewport();
            _viewport = view.Pos;
            if (!Mod.HudEnabled || KSA.Program.EditorFlag || !KSA.Program.DrawUI || v == null || v.IsDisposed ||
                KSA.Program.MainViewport.Mode == CameraMode.Map || KSA.Program.IsModalOpen() || KSA.Program.ConsoleWindow.IsOpen)
            {
                _previous = null;
                return;
            }
            foreach (Part part in v.Parts.Parts)
                if (Legs.TryGetValue(part, out var leg)) Items.Add((part, leg));
            if (Items.Count == 0) { _previous = null; return; }

            if (_previous != v) _selected = null;
            int chosen = -1;
            for (int i = 0; i < Items.Count; ++i)
                if (_selected == Items[i].Part.InstanceId) chosen = i;
            if (chosen == -1) _selected = null;
            float chrome = chosen >= 0 ? 17.18f : 13.18f;
            _width = Handles.Layout.Width;
            _em = Math.Min(Math.Min(ImGui.GetFontSize(), view.WorkSize.X / 78) * Handles.Scale,
                Math.Min(view.WorkSize.X / _width, view.WorkSize.Y / (chrome + 2)));
            if (_em < 1) return;
            float rows = Math.Clamp(MathF.Floor((view.WorkSize.Y * .82f / _em - chrome) / RowHeight), 1, 7);
            float visible = Math.Min(Items.Count, rows);
            float height = chrome + visible * RowHeight;
            float2 size = new(MathF.Floor(_width * _em), MathF.Floor(height * _em));
            ImGui.SetNextWindowPos(view.WorkPos + Handles.Position(view.WorkSize - size));
            ImGui.SetNextWindowSize(size);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * _em);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.5f * _em));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
            ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
            bool shown = ImGui.Begin("##magic-legs-hud"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoScrollWithMouse |
                ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoFocusOnAppearing);
            ImGui.PopStyleColor();
            ImGui.PopStyleVar(3);
            try
            {
                if (!shown) return;
                _pos = ImGui.GetWindowPos();
                var draw = ImGui.GetWindowDrawList();
                _frames++;
                Handles.Draw(draw, view, _em, true);
                Header(draw, v);
                Level(draw, v);
                Rows(draw, v, visible);
                if (chosen >= 0) Details(draw, v, chosen, 13.06f + visible * RowHeight);
                Map(draw, v);
                if (_hover >= 0) PointAtFoot(v, Items[_hover].Leg.Pad, size);
                _previous = v;
            }
            finally { ImGui.End(); }
        }

        private static void Header(ImDrawListPtr d, Vehicle v)
        {
            float em = _em;
            Text(d, At(4.57f, 1.12f), 1.04f * em, Ink, "SUSPENSION"u8, 6.1f * em);
            int bearing = 0;
            foreach (var item in Items) if (item.Leg.Load > 1) ++bearing;
            Text(d, At(8.97f, 1.12f), .85f * em, Teal, $"{bearing}/{Items.Count}", 2.2f * em);
            float2 reset = At(_width - 6.6f, .4f), hit = new float2(4.2f, 1.45f) * em;
            _reset = reset + hit * .5f - _viewport;
            ImGui.SetCursorScreenPos(reset);
            if (ImGui.InvisibleButton("reset-all"u8, hit) && v.IsControllable)
            {
                _selected = null;
                Masters.GetValue(v, static _ => new Master()).Values = Trim.Nominal;
                foreach (var part in v.Parts.Parts)
                    if (Adjustments.TryGetValue(part, out var control)) control.Requested = Trim.Follow;
                _wake = v;
            }
            d.AddRectFilled(reset, reset + hit, ImGui.IsItemHovered() ? Track : Tile, .2f * em);
            Text(d, reset + hit * .5f, .9f * em, v.IsControllable ? Ink : Dim, "Reset all"u8, 3.85f * em);
            ImGui.SetItemTooltip("Restore vessel masters to 100%% and link every leg."u8);
            ImGui.SetCursorScreenPos(At(_width - 2.2f, .36f));
            if (ImGui.InvisibleButton("close"u8, new float2(1.55f * em))) Mod.HudEnabled = false;
            var at = At(_width - 1.42f, 1.13f);
            d.AddCircleFilled(at, .65f * em, ImGui.IsItemHovered() ? Track : Tile);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float2 off = new float2(.25f, .25f * sign) * em;
                d.AddLine(at - off, at + off, Ink, .1f * em);
            }
            ImGui.SetItemTooltip("Hide until enabled in Mods > Magic Legs."u8);
            d.AddLine(At(.6f, 2.05f), At(_width - .6f, 2.05f), Track);
        }

        private static void Level(ImDrawListPtr d, Vehicle v)
        {
            Vector3 up = v.Orbit.StateVectors.PositionCci.Normalized().Transform(v.GetBody2Cci().Inverse()).ToBepu();
            _vertical = float.IsFinite(up.LengthSquared()) && up.LengthSquared() > .5f;
            _lean = _vertical ? Lean.FromUp(up) : default;
            float em = _em;
            var hub = At(9.52f, 5.36f);
            float r = 2.48f * em;
            d.AddCircleFilled(hub, r, Tile, 56);
            d.AddCircle(hub, r, Track, 56);
            d.AddCircle(hub, r * .5f, Track, 40);
            d.AddLine(hub - new float2(r, 0), hub + new float2(r, 0), Track);
            d.AddLine(hub - new float2(0, r), hub + new float2(0, r), Track);
            float range = _lean.Angle <= 5 ? 5 : _lean.Angle <= 15 ? 15 : _lean.Angle <= 45 ? 45 : 180;
            if (_vertical)
            {
                var dot = hub + new float2(_lean.Right, -_lean.Forward) * (r / range);
                d.AddLine(hub, dot, Gold, Math.Max(1, em * .09f));
                d.AddCircleFilled(dot, .26f * em, _lean.Angle < .25f ? Teal : Gold, 20);
            }
            float center = (12.02f + _width) * .5f, w = (_width - 12.4f) * em;
            Text(d, At(center, 2.83f), .9f * em, Muted, "TILT"u8, w);
            Text(d, At(center, 4.05f), 1.25f * em, Ink, _vertical ? $"{_lean.Angle:F2}°" : "--", w);
            Text(d, At(center, 5.38f), .94f * em, Teal, _vertical ? $"F {_lean.Forward:+0.00;-0.00;0.00}°" : "--", w);
            Text(d, At(center, 6.51f), .94f * em, Teal, _vertical ? $"R {_lean.Right:+0.00;-0.00;0.00}°" : "--", w);
            Text(d, At(center, 7.69f), .8f * em, Muted, $"Ring {range:F0}°", w);
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(At(7, 2.3f), At(_width - .5f, 8.14f)))
                ImGui.SetTooltip("Lean from local vertical. Dot points toward the low side.\nF = up on the map, R = right. Increase spring there to level."u8);
        }

        private static void Rows(ImDrawListPtr d, Vehicle v, float visible)
        {
            float em = _em;
            float width = _width - 1.2f - (visible < Items.Count ? 1 : 0);
            float column = width - 9;
            Text(d, At(4.66f, 8.98f), .83f * em, Muted, "LEG   STROKE    kN"u8, 7.88f * em);
            Text(d, At(9.1f + column * .5f, 8.98f), .8f * em, Muted, "SPRING / DAMPING"u8, (column + .5f) * em);
            Row(d, v, -1, At(.6f, 9.55f), width, column);
            ImGui.SetCursorScreenPos(At(.6f, 11.62f));
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(0));
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, Math.Min(em, ImGui.GetStyle().ScrollbarSize));
            bool show = ImGui.BeginChild("legs"u8, new float2(_width - 1.2f, visible * RowHeight) * em,
                ImGuiChildFlags.None, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove);
            try
            {
                if (!show) return;
                if (v != _previous) ImGui.SetScrollY(0);
                var first = ImGui.GetCursorScreenPos();
                var draw = ImGui.GetWindowDrawList();
                float pitch = RowHeight * em;
                int top = Math.Max(0, (int)(ImGui.GetScrollY() / pitch));
                for (int i = top; i < Math.Min(Items.Count, top + (int)visible + 1); i++)
                    Row(draw, v, i, first + new float2(0, i * pitch), width, column);
                ImGui.SetCursorScreenPos(first);
                ImGui.Dummy(new float2(width * em, Items.Count * pitch - .1f * em));
            }
            finally { ImGui.EndChild(); ImGui.PopStyleVar(2); }
            Text(d, At(_width * .48f, 12.08f + visible * RowHeight), .7f * em, Muted,
                v.IsControllable ? "Select leg  /  Right-click to link"u8 : "Full vehicle control required"u8, (_width - 3) * em);
        }

        private static void Row(ImDrawListPtr d, Vehicle v, int i, float2 pos, float width, float column)
        {
            float em = _em;
            var size = new float2(width, RowHeight - .15f) * em;
            bool hot = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(pos, pos + size);
            if (hot) _hover = i;
            d.AddRectFilled(pos, pos + size, hot || (i >= 0 && _selected == Items[i].Part.InstanceId) ? Track : Tile, .2f * em);
            var mid = pos + new float2(0, size.Y / 2);
            if (i < 0) Text(d, mid + new float2(4 * em, 0), 1.04f * em, Ink, "MASTER"u8, 8 * em);
            else
            {
                if (i == 0) _select = mid + new float2(4 * em, 0) - _viewport;
                if (hot && ImGui.GetMousePos().X < pos.X + 8 * em && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Select(i);
                var leg = Items[i].Leg;
                float stroke = Math.Clamp(leg.Shown / Mod.Tuning.TravelM, 0, 1);
                float rating = Mod.Tuning.CrashMPa * 1e6f * Mod.Tuning.LoadAreaM2 * MathF.Pow((float)Items[i].Part.Scale.X, 2);
                float force = Math.Clamp(leg.Load / rating, 0, 1);
                Text(d, mid + new float2(.76f * em, 0), em, Ink, $"{i + 1}", 1.3f * em);
                Text(d, mid + new float2(3.04f, -.18f) * em, .92f * em, Ink, $"{stroke * 100:F0}%", 3.2f * em);
                Text(d, mid + new float2(6.26f, -.18f) * em, .92f * em, Ink, $"{leg.Load / 1000:F1}", 3.25f * em);
                Bar(d, mid + new float2(1.62f, .51f) * em, em * 2.9f, stroke);
                Bar(d, mid + new float2(4.69f, .51f) * em, em * 3.12f, force);
                if (hot && ImGui.GetMousePos().X < pos.X + 8 * em)
                    ImGui.SetTooltip($"Leg {i+1}    Peak {leg.PeakLoad/1000:F1} kN\nTravel {leg.Shown * Items[i].Part.Scale.X * 1000:F0} mm    Rating {rating / 1000:F1} kN");
            }
            ImGui.PushID(i + 1);
            try
            {
                Text(d, mid + new float2(8.38f, -.46f) * em, .82f * em, SpringColor, "S"u8, .72f * em);
                Text(d, mid + new float2(8.38f, .46f) * em, .82f * em, DamperColor, "D"u8, .72f * em);
                Slider(d, v, i, true, mid + new float2(9, -.46f) * em, column * em);
                Slider(d, v, i, false, mid + new float2(9, .46f) * em, column * em);
            }
            finally { ImGui.PopID(); }
        }

        private static void Bar(ImDrawListPtr d, float2 at, float width, float fill)
        {
            float h = Math.Max(1, .13f * _em);
            d.AddRectFilled(at, at + new float2(width, h), Track);
            if (fill > 0) d.AddRectFilled(at, at + new float2(fill * width, h), fill > .9f ? Red : Teal);
        }

        private static void Slider(ImDrawListPtr d, Vehicle v, int i, bool spring, float2 mid, float width, bool valve = false)
        {
            float em = _em;
            bool master = i < 0;
            Trim ceiling = master ? new Trim(2, 2) : VesselValues(v);
            Trim values = master ? VesselValues(v) : Items[i].Leg.Control.Requested;
            float cap = spring ? ceiling.Spring : ceiling.Damping;
            float desired = spring ? values.Spring : values.Damping;
            if (valve)
            {
                cap = values.Resolve(ceiling).Damping;
                desired = spring ? values.Compression : values.Rebound;
            }
            bool linked = desired == Trim.Linked;
            float value = linked ? cap : Math.Min(desired, cap);
            float2 start = mid + new float2(.38f * em, 0);
            float length = width - 3.65f * em;
            var center = start + new float2(.5f * length, 0) - _viewport;
            if (valve) { if (spring) _compression = center; else _rebound = center; }
            else if (i == -1) { if (spring) _spring = center; else _damping = center; }
            else if (i == 0) { if (spring) _firstSpring = center; else _firstDamping = center; }
            bool held = false, over = false;
            if (v.IsControllable)
            {
                ImGui.SetCursorScreenPos(mid - new float2(0, .46f * em));
                ImGui.InvisibleButton(spring ? "spring"u8 : "damping"u8, new float2(width, .92f * em));
                held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
                over = ImGui.IsItemHovered();
                float wheel = ImGui.GetIO().MouseWheel;
                Trim next = values;
                if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
                {
                    float reset = master ? 1 : Trim.Linked;
                    if (valve) next = spring ? values with { Compression = reset } : values with { Rebound = reset };
                    else next = spring ? values with { Spring = reset } : values with { Damping = reset };
                }
                else if (held || over && wheel != 0 && ImGui.GetIO().KeyCtrl)
                {
                    float request = held ? 2 * (ImGui.GetMousePos().X - start.X) / length : value + .01f * MathF.Sign(wheel);
                    request = Math.Clamp(MathF.Round(request * 100) / 100, 0, cap);
                    if (valve) next = spring ? values with { Compression = request } : values with { Rebound = request };
                    else next = values.Set(spring, request, ceiling);
                }
                if (next != values)
                {
                    if (master) Masters.GetValue(v, static _ => new Master()).Values = next;
                    else Items[i].Leg.Control.Requested = next;
                    _wake = v;
                }
                if (over || held)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    if (master) ImGui.SetTooltip("Vessel ceiling, relative to Settings. Right-click for 100%%."u8);
                    else if (valve) ImGui.SetTooltip($"Valve ceiling {cap*100:F0}%%. Right-click to follow leg damping.");
                    else if (linked) ImGui.SetTooltip("Following master. Drag to override. Ctrl+wheel for 1%%."u8);
                    else ImGui.SetTooltip($"Limit {desired * 100:F0}%%   Master {cap * 100:F0}%%\nRight-click to follow master.");
                }
            }
            bool gas = spring && !valve;
            var color = gas ? (v.IsControllable ? SpringColor : SpringDim) : (v.IsControllable ? DamperColor : DamperDim);
            var end = start + new float2(length, 0);
            var knob = start + new float2(value * .5f * length, 0);
            d.AddLine(start, end, Track, .19f * em);
            d.AddLine(start, knob, color, .19f * em);
            if (!master)
            {
                var tick = start + new float2(cap * .5f * length, 0);
                d.AddLine(tick - new float2(0, .33f * em), tick + new float2(0, .33f * em), Ink, .09f * em);
            }
            if (!master && !linked) d.AddCircle(knob, .37f * em, Gold, 16, Math.Max(1, .09f * em));
            d.AddCircleFilled(knob, (over || held ? .32f : .24f) * em, color, 16);
            Text(d, end + new float2(1.7f * em, 0), .86f * em, color, $"{value * 100:F0}%", 2.7f * em);
        }

        private static float2 Project(double3 p) => new((float)-p.Z, (float)-p.Y);

        private static void Select(int i)
        {
            uint id = Items[i].Part.InstanceId;
            _selected = _selected == id ? null : id;
        }

        private static void Details(ImDrawListPtr d, Vehicle v, int i, float y)
        {
            var control = Items[i].Leg.Control;
            float em = _em;
            float middle = (_width - 1.4f) * .5f;
            var at = At(.6f, y);
            d.AddLine(at, At(_width - .6f, y), Track);
            Text(d, At(2.33f, y + .98f), em, Gold, $"LEG {i+1}", 3.4f * em);
            Text(d, At(middle, y + .98f), .9f * em, Ink, $"Peak {Items[i].Leg.PeakLoad / 1000:F1} kN", 5.8f * em);
            var reset = At(_width - 6.5f, y + .3f);
            var hit = new float2(5.9f, 1.33f) * em;
            _resetLeg = reset + hit * .5f - _viewport;
            ImGui.SetCursorScreenPos(reset);
            if (ImGui.InvisibleButton("reset-leg"u8, hit) && v.IsControllable)
            {
                control.Requested = Trim.Follow;
                _wake = v;
            }
            d.AddRectFilled(reset, reset + hit, ImGui.IsItemHovered() ? Track : Tile, .2f * em);
            Text(d, reset + hit * .5f, .86f * em, Ink, "Reset leg"u8, 5.4f * em);
            ImGui.SetItemTooltip("Link this leg to both masters and clear valve overrides."u8);
            Text(d, At(4.6f, y + 2.18f), .86f * em, Muted, "COMPRESSION"u8, 7 * em);
            Text(d, At(4.6f, y + 3.1f), .86f * em, Muted, "REBOUND"u8, 7 * em);
            Slider(d, v, i, true, At(9.6f, y + 2.18f), (_width - 10.8f) * em, true);
            Slider(d, v, i, false, At(9.6f, y + 3.1f), (_width - 10.8f) * em, true);
        }

        private static void Map(ImDrawListPtr d, Vehicle v)
        {
            float em = _em;
            var center = At(3.59f, 5.36f);
            float r = 3.04f * em;
            var origin = v.CenterOfMassAsmb;
            float span = .1f;
            foreach (var item in Items)
            {
                var p = Project(item.Leg.Pad - origin);
                Points.Add(p);
                span = Math.Max(span, p.Length());
            }
            foreach (var part in v.Parts.Parts)
            {
                var (a,b) = part.BoundingBoxVehicleAsmb;
                if (a.Y > b.Y || a.Z > b.Z) continue;
                var lo = Project(a - origin);
                var hi = Project(b - origin);
                float extent = new float2(Math.Max(Math.Abs(lo.X), Math.Abs(hi.X)), Math.Max(Math.Abs(lo.Y), Math.Abs(hi.Y))).Length();
                if (float.IsFinite(extent)) span = Math.Max(span, extent);
            }
            float scale = (r - .5f * em) / span;
            d.AddCircleFilled(center, r, Tile, 64);
            d.AddCircle(center, r, Track, 64);
            d.AddLine(center - new float2(r, 0), center + new float2(r, 0), Track);
            d.AddLine(center - new float2(0, r), center + new float2(0, r), Track);
            foreach (var part in v.Parts.Parts)
            {
                if (Legs.TryGetValue(part, out _)) continue;
                var (a,b) = part.BoundingBoxVehicleAsmb;
                var lo = center + Project(b - origin) * scale;
                var hi = center + Project(a - origin) * scale;
                if (!(lo.X < hi.X && lo.Y < hi.Y && float.IsFinite((hi - lo).Length()))) continue;
                d.AddRectFilled(lo, hi, new ImColor8(155, 190, 215, 32), .1f * em);
                d.AddRect(lo, hi, Track, .1f * em);
            }
            float best = .77f * em;
            for (int i = 0; i < Items.Count; ++i)
            {
                var at = Points[i] = center + Points[i] * scale;
                var mount = Items[i].Part;
                d.AddLine(center + Project(mount.PositionVehicleAsmb - origin) * scale, at, Muted, .14f * em);
                float distance = (ImGui.GetMousePos() - at).Length();
                if (distance < best && ImGui.IsWindowHovered()) { best = distance; _hover = i; }
            }
            _firstMarker = Points[0] - _viewport;
            if (_hover >= 0 && ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left)
                && (ImGui.GetMousePos() - Points[_hover]).Length() < .77f * em) Select(_hover);
            d.AddCircleFilled(center, .15f * em, Gold, 16);
            Text(d, center - new float2(0, r - .26f * em), .71f * em, Muted, "F"u8, em);
            for (int i = 0; i < Items.Count; ++i)
                if (i != _hover) Marker(d, i, false);
            if (_hover >= 0) Marker(d, _hover, true);
        }

        private static void Marker(ImDrawListPtr d, int i, bool selected)
        {
            var at = Points[i];
            var leg = Items[i].Leg;
            var color = selected || _selected == Items[i].Part.InstanceId ? Gold : leg.Load > 1 ? Teal : Muted;
            d.AddCircleFilled(at, .63f * _em, new ImColor8(9, 18, 25, 255), 24);
            d.AddCircle(at, .63f * _em, color, 24, (selected ? .16f : .09f) * _em);
            Text(d, at, .92f * _em, color, $"{i + 1}", _em);
        }

        private static void PointAtFoot(Vehicle v, double3 pad, float2 size)
        {
            var camera = KSA.Program.MainViewport.GetCamera();
            var view = ImGui.GetMainViewport();
            var uv = camera.EgoToScreen(pad.Transform(v.GetMatrixAsmb2Ego(camera))) / camera.ScreenSize;
            if (!(uv.X >= 0 && uv.X <= 1 && uv.Y >= 0 && uv.Y <= 1)) return;
            var tip = view.Pos + uv * view.Size;
            if (tip.X >= _pos.X && tip.Y >= _pos.Y && tip.X <= _pos.X + size.X && tip.Y <= _pos.Y + size.Y) return;
            var start = new float2(tip.X < _pos.X + size.X * .5f ? _pos.X : _pos.X + size.X,
                Math.Clamp(ImGui.GetMousePos().Y, _pos.Y, _pos.Y + size.Y));
            float distance = (tip - start).Length();
            if (distance < _em) return;
            var dir = (tip - start) / distance;
            var end = tip - dir * _em;
            var side = new float2(-dir.Y, dir.X) * (.39f * _em);
            var d = ImGui.GetForegroundDrawList(view);
            d.AddLine(start, end, Panel, .27f * _em);
            d.AddLine(start, end, Red, .14f * _em);
            d.AddTriangleFilled(tip, end + side, end - side, Red);
        }
    }
}
