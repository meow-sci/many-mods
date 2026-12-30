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
#if MAGIC_LEGS_PROFILE
        using var measurement = new Perf.Scope(Perf.Phase.Hud);
#endif
        try { Hud.Draw(); }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    private static class Hud
    {
        private static readonly ImColor8 Panel = new(3, 7, 11, 206), Red = new(255, 148, 124, 255);
        private static readonly ImColor8 SpringColor = new(124, 235, 108, 255), DamperColor = new(94, 163, 255, 255);
        private static readonly ImColor8 CompressionColor = new(255, 145, 110, 255), ReboundColor = new(199, 156, 255, 255);
        private static readonly ImColor8 Empty = new(201, 209, 215, 255), Caption = new(10, 17, 24, 255);
        private enum Channel { Spring, Damping, Compression, Rebound }
        private static readonly HudHandles Handles = new();
        private static readonly List<(Part Part, Leg Leg)> Items = [];
        private static readonly List<float2> Points = [];
        private static readonly List<(float2 Lo, float2 Hi)> Boxes = [];
        private static bool _controllable;
        private static Vehicle? _previous;
        private static Lean _lean;
        private static bool _vertical;
        private static int _hover;
        private static uint? _selected;
        private static float2 _select, _firstMarker, _resetLeg, _compression, _rebound;
        private static float2 _spring, _damping, _reset;
        private static float2 _masterSpring, _masterDamping, _masterCompression, _masterRebound, _masterReset;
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
            masterSpring = Point(_masterSpring), masterDamping = Point(_masterDamping), masterReset = Point(_masterReset),
            masterCompression = Point(_masterCompression), masterRebound = Point(_masterRebound), reset = Point(_reset),
            mods = Center(Menu.ModsHeader), menu = Center(Menu.ModHeader),
            settingsItem = Point(Mod.SettingsPoint), hudItem = Point(Mod.HudPoint), menuOpen = Menu.LastFrameOpen
        };

        internal static void Draw()
        {
            Items.Clear();
            Points.Clear();
            _hover = -1;
            _resetLeg = _spring = _damping = _compression = _rebound = _select = default;
            _masterSpring = _masterDamping = _masterCompression = _masterRebound = _masterReset = default;
            var v = KSA.Program.ControlledVehicle;
            var view = ImGui.GetMainViewport();
            _viewport = view.Pos;
            if (!_hasLegs || !Mod.HudEnabled || KSA.Program.EditorFlag || !KSA.Program.DrawUI || v == null || v.IsDisposed ||
                v.Parts.Modules.Get<KeyframeAnimationModule>().IsEmpty || KSA.Program.MainViewport.Mode == CameraMode.Map || KSA.Program.IsModalOpen() || KSA.Program.ConsoleWindow.IsOpen)
            {
                _selected = null;
                _previous = null;
                return;
            }
            foreach (Part part in v.Parts.Parts)
                if (part.Template.Id == Stock && Legs.TryGetValue(part, out var leg)) Items.Add((part, leg));
            if (Items.Count == 0) { _selected = null; _previous = null; return; }

            if (_previous != v || (_selected.HasValue && !Items.Exists(item => item.Part.InstanceId == _selected)))
                _selected = null;
            _controllable = v.IsControllable;
            const float chrome = 13.18f;
            _width = Handles.Layout.Width;
            _em = Math.Min(Math.Min(ImGui.GetFontSize(), view.WorkSize.X / 78) * Handles.Scale,
                Math.Min(view.WorkSize.X / _width, view.WorkSize.Y / (chrome + 2)));
            if (_em < 1) return;
            float rows = Math.Clamp(MathF.Floor((view.WorkSize.Y * .82f / _em - chrome) / RowHeight), 1, 7);
            float visible = Math.Min(Items.Count, rows);
            float height = chrome + visible * RowHeight;
            float2 size = new(MathF.Floor(_width * _em), MathF.Floor(height * _em));
            var room = view.WorkSize - size;
            ImGui.SetNextWindowPos(view.WorkPos + Handles.Position(room));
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
                Handles.Draw(draw, view, _em, room);
                Header(draw, v);
                Level(draw, v);
                Rows(draw, v, visible);
                Map(draw, v);
                if (_hover >= 0) PointAtFoot(v, Items[_hover].Leg.Pad, size);
#if MAGIC_LEGS_PROFILE
                Perf.DrawList(draw);
#endif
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
            if (ImGui.InvisibleButton("reset-all"u8, hit) && _controllable)
            {
                _selected = null;
                Masters.GetValue(v, static _ => new Master()).Values = Trim.Nominal;
                foreach (var part in v.Parts.Parts)
                    if (Adjustments.TryGetValue(part, out var control)) control.Requested = Trim.Follow;
                _wake = v;
            }
            d.AddRectFilled(reset, reset + hit, ImGui.IsItemHovered() ? Track : Tile, .2f * em);
            Text(d, reset + hit * .5f, .9f * em, _controllable ? Ink : Dim, "Reset all"u8, 3.85f * em);
            ImGui.SetItemTooltip("Restore vessel defaults and clear all leg overrides."u8);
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
            // Pass interpolations directly to ImString. A string-valued conditional allocates.
            if (_vertical)
            {
                Text(d, At(center, 4.05f), 1.25f * em, Ink, $"{_lean.Angle:F2}°", w);
                Text(d, At(center, 5.38f), .94f * em, Teal, $"F {_lean.Forward:+0.00;-0.00;0.00}°", w);
                Text(d, At(center, 6.51f), .94f * em, Teal, $"R {_lean.Right:+0.00;-0.00;0.00}°", w);
            }
            else Text(d, At(center, 4.05f), 1.25f * em, Ink, "--"u8, w);
            Text(d, At(center, 7.69f), .8f * em, Muted, $"Ring {range:F0}°", w);
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(At(7, 2.3f), At(_width - .5f, 8.14f)))
                ImGui.SetTooltip("Lean from local vertical. Dot points toward the low side.\nF = up on the map, R = right. Increase spring there to level."u8);
        }

        private static void Rows(ImDrawListPtr d, Vehicle v, float visible)
        {
#if MAGIC_LEGS_PROFILE
            using var measurement = new Perf.Scope(Perf.Phase.Rows);
#endif
            float em = _em;
            float width = _width - 1.2f - (visible < Items.Count ? 1 : 0);
            float column = (width - 9.55f) * .5f;
            Text(d, At(1.27f, 8.98f), .75f * em, Muted, "LEG"u8, 1.19f * em);
            Text(d, At(4.02f, 8.98f), .75f * em, Muted, "COMPRESSION"u8, 4.02f * em);
            Text(d, At(7.33f, 8.98f), .75f * em, Muted, "FORCE"u8, 2.25f * em);
            Text(d, At(8.79f + column, 8.98f), .8f * em, Muted, "SETTINGS"u8, 2 * column * em);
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
#if MAGIC_LEGS_PROFILE
                Perf.DrawList(draw);
#endif
                ImGui.SetCursorScreenPos(first);
                ImGui.Dummy(new float2(width * em, Items.Count * pitch - .1f * em));
            }
            finally { ImGui.EndChild(); ImGui.PopStyleVar(2); }
            Text(d, At(_width * .48f, 12.08f + visible * RowHeight), .7f * em, Muted,
                !_controllable ? "Full vehicle control required"u8 :
                "Drag to tune  /  Right-click to link"u8, (_width - 3) * em);
        }

        private static void Row(ImDrawListPtr d, Vehicle v, int i, float2 pos, float width, float column)
        {
            float em = _em;
            bool master = i < 0;
            var size = new float2(width, RowHeight - .15f) * em;
            bool hot = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(pos, pos + size);
            if (hot) _hover = i;
            bool selected = !master && _selected == Items[i].Part.InstanceId;
            d.AddRectFilled(pos, pos + size, hot || selected ? Track : Tile, .2f * em);
            if (selected) d.AddRectFilled(pos, pos + new float2(.13f * em, size.Y), Gold, .06f * em);
            var mid = pos + new float2(0, size.Y / 2);
            if (master)
                Text(d, mid + new float2(3.75f * em, 0), 1.04f * em, Ink, "MASTER"u8, 7 * em);
            else
            {
                if (i == 0) _select = mid + new float2(4 * em, 0) - _viewport;
                var leg = Items[i].Leg;
                float stroke = Math.Clamp(leg.Shown / Mod.Tuning.TravelM, 0, 1);
                float rating = Mod.Tuning.CrashMPa * 1e6f * Mod.Tuning.LoadAreaM2 * MathF.Pow((float)Items[i].Part.Scale.X, 2);
                float force = Math.Clamp(leg.Load / rating, 0, 1);
                Text(d, mid + new float2(.67f * em, 0), em, selected ? Gold : Ink, $"{i + 1}", 1.15f * em);
                Text(d, mid + new float2(3.24f, -.18f) * em, .92f * em, Ink, $"{stroke * 100:F0}%", 2.84f * em);
                Text(d, mid + new float2(6.53f, -.18f) * em, .92f * em, Ink, $"{leg.Load / 1000:F1} kN", 3.38f * em);
                Bar(d, mid + new float2(1.79f, .51f) * em, em * 2.9f, stroke);
                Bar(d, mid + new float2(4.98f, .51f) * em, em * 3.1f, force);
                if (hot && ImGui.GetMousePos().X < pos.X + 8.15f * em)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Select(i);
                    ImGui.SetTooltip($"Leg {i+1}    Peak {leg.PeakLoad/1000:F1} kN\nTravel {leg.Shown * Items[i].Part.Scale.X * 1000:F0} mm    Rating {rating / 1000:F1} kN");
                }
            }

            var grid = mid + new float2(8.19f * em, 0);
            float cell = column * em;
            var top = grid - new float2(0, .46f * em);
            var bottom = grid + new float2(0, .46f * em);
            var across = new float2(cell, 0);
            var values = master ? VesselValues(v) : Items[i].Leg.Control.Requested;
            var target = values;
            var ceiling = master ? new Trim(2, 2) : VesselValues(v);
            ImGui.PushID(master ? -1 : unchecked((int)Items[i].Part.InstanceId));
            try
            {
                Capsule(d, i, top, cell, Channel.Spring, ceiling, ref target);
                Capsule(d, i, top + across, cell, Channel.Damping, ceiling, ref target);
                Capsule(d, i, bottom, cell, Channel.Compression, ceiling, ref target);
                Capsule(d, i, bottom + across, cell, Channel.Rebound, ceiling, ref target);
                var defaults = master ? Trim.Nominal : Trim.Follow;
                if (target != defaults && ResetRow(d, i, mid + new float2((width - .71f) * em, 0)))
                    target = defaults;
            }
            finally { ImGui.PopID(); }

            if (target == values) return;
            if (master) Masters.GetValue(v, static _ => new Master()).Values = target;
            else Items[i].Leg.Control.Requested = target;
            _wake = v;
        }

        private static bool ResetRow(ImDrawListPtr d, int i, float2 at)
        {
            float em = _em;
            if (i == 0) _resetLeg = at - _viewport;
            if (i < 0) _masterReset = at - _viewport;
            var half = new float2(.60f, .82f) * em;
            ImGui.SetCursorScreenPos(at - half);
            bool pressed = ImGui.InvisibleButton("clear-row"u8, half * 2);
            bool hot = ImGui.IsItemHovered();
            if (hot && _controllable) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetItemTooltip(i < 0 ? "Reset vessel limits. Keep individual leg overrides."u8
                : "Clear all overrides for this leg."u8);
            d.AddCircleFilled(at, .5f * em, hot ? Track : Tile, 16);
            var color = !_controllable ? Dim : hot ? Ink : Gold;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var off = new float2(.21f, sign * .21f) * em;
                d.AddLine(at - off, at + off, color, Math.Max(1, .12f * em));
            }
            return pressed && _controllable;
        }

        private static ImColor8 Color(Channel channel) => channel switch
        {
            Channel.Spring => SpringColor,
            Channel.Damping => DamperColor,
            Channel.Compression => CompressionColor,
            _ => ReboundColor
        };

        private static void Capsule(ImDrawListPtr d, int i, float2 mid, float width,
            Channel channel, Trim ceiling, ref Trim values)
        {
            bool master = i < 0;
            bool valve = channel is Channel.Compression or Channel.Rebound;
            var caps = values.Limits(ceiling);
            var (desired, cap) = channel switch
            {
                Channel.Spring => (values.Spring, caps.Spring),
                Channel.Damping => (values.Damping, caps.Damping),
                Channel.Compression => (values.Compression, caps.Compression),
                _ => (values.Rebound, caps.Rebound)
            };
            float value = desired == Trim.Linked ? cap : Math.Min(desired, cap);
            float em = _em;
            float radius = .39f * em;
            var lo = mid + new float2(.86f * em, -radius);
            var hi = mid + new float2(width - .1f * em, radius);
            var center = (lo + hi) * .5f - _viewport;
            if (master)
            {
                switch (channel)
                {
                    case Channel.Spring: _masterSpring = center; break;
                    case Channel.Damping: _masterDamping = center; break;
                    case Channel.Compression: _masterCompression = center; break;
                    case Channel.Rebound: _masterRebound = center; break;
                }
            }
            else if (i == 0)
            {
                switch (channel)
                {
                    case Channel.Spring: _spring = center; break;
                    case Channel.Damping: _damping = center; break;
                    case Channel.Compression: _compression = center; break;
                    case Channel.Rebound: _rebound = center; break;
                }
            }

            // Capture a drag on the original leg and channel even when the pointer
            // travels outside its cell. The reset slot never changes the bar width.
            ImGui.SetCursorScreenPos(mid + new float2(.76f, -.46f) * em);
            ImGui.PushID((int)channel);
            ImGui.InvisibleButton("meter"u8, new float2(width - .76f * em, .92f * em));
            ImGui.PopID();
            bool held = _controllable && ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
            bool over = ImGui.IsItemHovered();
            if (held || over)
            {
                if (_controllable) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEW);
                float wheel = ImGui.GetIO().MouseWheel;
                bool reset = over && ImGui.IsMouseClicked(ImGuiMouseButton.Right);
                if (_controllable && (reset || held || over && wheel != 0 && ImGui.GetIO().KeyCtrl))
                {
                    float request = held ? 2 * (ImGui.GetMousePos().X - lo.X) / (hi.X - lo.X) : value + .01f * MathF.Sign(wheel);
                    request = reset ? (master && !valve ? 1 : Trim.Linked) : Math.Clamp(MathF.Round(request * 100) / 100, 0, cap);
                    values = channel switch
                    {
                        Channel.Spring when reset => values with { Spring = request },
                        Channel.Damping when reset => values with { Damping = request },
                        Channel.Spring => values.Set(true, request, ceiling),
                        Channel.Damping => values.Set(false, request, ceiling),
                        Channel.Compression => values with { Compression = request },
                        _ => values with { Rebound = request }
                    };
                    desired = channel == Channel.Spring ? values.Spring : request;
                    value = desired == Trim.Linked ? cap : desired;
                }
                string effect = channel switch
                {
                    Channel.Spring => "Spring sets resting height.",
                    Channel.Damping => "Damping limits compression and rebound.",
                    Channel.Compression => "Compression resists shortening on touchdown.",
                    _ => "Rebound resists extension afterward."
                };
                string hint = !_controllable ? "Full vehicle control required." :
                    master && !valve ? "Right-click for 100%%." :
                    master ? "Right-click to follow damping." : "Right-click to follow vessel limits.";
                if (desired > cap)
                    ImGui.SetTooltip($"{effect}\nLimit {cap * 100:F0}%%   Saved {desired * 100:F0}%%   Full bar 200%%\n{hint}");
                else ImGui.SetTooltip($"{effect}\nLimit {cap * 100:F0}%%   Full bar 200%%\n{hint}");
            }

            bool overridden = (!master || valve) && desired != Trim.Linked;
            var color = Color(channel);
            Text(d, mid + new float2(.42f * em, 0), .83f * em, color, channel switch
            {
                Channel.Spring => "S"u8,
                Channel.Damping => "D"u8,
                Channel.Compression => "C"u8,
                _ => "R"u8
            }, .72f * em);
            // Round only the outside end of each segment. This shares a draw command across
            // meters. Use a scissor only if the cutoff crosses one of the circular end caps.
            var ink = overridden ? Gold : color;
            float filled = (hi.X - lo.X) * value * .5f;
            if (value <= 0 || value >= 2)
                d.AddRectFilled(lo, hi, value <= 0 ? Empty : ink, radius);
            else if (filled >= radius && hi.X - lo.X - filled >= radius)
            {
                d.AddRectFilled(lo, hi, Empty, radius);
                d.AddRectFilled(lo, new float2(lo.X + filled, hi.Y), ink, radius, ImDrawFlags.RoundCornersLeft);
            }
            else
            {
                d.AddRectFilled(lo, hi, Empty, radius);
                d.PushClipRect(lo, new float2(lo.X + filled, hi.Y), true);
                d.AddRectFilled(lo, hi, ink, radius);
                d.PopClipRect();
            }
            if (overridden || over || held) d.AddRect(lo, hi, overridden ? Gold : Ink, radius);
            Text(d, (lo + hi) * .5f, .78f * em, Caption, $"{value * 100:F0}%", hi.X - lo.X - .15f * em);
        }

        private static void Bar(ImDrawListPtr d, float2 at, float width, float fill)
        {
            float h = Math.Max(1, .13f * _em);
            d.AddRectFilled(at, at + new float2(width, h), Track);
            if (fill > 0) d.AddRectFilled(at, at + new float2(fill * width, h), fill > .9f ? Red : Teal);
        }

        private static float2 Project(double3 p) => new((float)-p.Z, (float)-p.Y);

        private static void Select(int i)
        {
            uint id = Items[i].Part.InstanceId;
            _selected = _selected == id ? null : id;
        }

        private static void Map(ImDrawListPtr d, Vehicle v)
        {
#if MAGIC_LEGS_PROFILE
            using var measurement = new Perf.Scope(Perf.Phase.Map);
#endif
            float em = _em;
            var center = At(3.59f, 5.36f);
            float r = 3.04f * em;
            var origin = v.CenterOfMassAsmb;
            Boxes.Clear();
            float spanSquared = .01f;
            foreach (var item in Items)
            {
                var p = Project(item.Leg.Pad - origin);
                Points.Add(p);
                spanSquared = Math.Max(spanSquared, p.X * p.X + p.Y * p.Y);
            }
            // Snapshot each projected box once. Assemblies and animated subparts can move
            // without changing the part count, so reuse storage, not geometry across frames.
            foreach (var part in v.Parts.Parts)
            {
                var (a, b) = part.BoundingBoxVehicleAsmb;
                if (a.Y > b.Y || a.Z > b.Z) continue;
                var lo = Project(b - origin);
                var hi = Project(a - origin);
                float x = Math.Max(Math.Abs(lo.X), Math.Abs(hi.X));
                float y = Math.Max(Math.Abs(lo.Y), Math.Abs(hi.Y));
                float extent = x * x + y * y;
                if (!float.IsFinite(extent)) continue;
                spanSquared = Math.Max(spanSquared, extent);
                if (part.Template.Id != Stock || !Legs.TryGetValue(part, out _)) Boxes.Add((lo, hi));
            }
            float scale = (r - .5f * em) / MathF.Sqrt(spanSquared);
            d.AddCircleFilled(center, r, Tile, 40);
            d.AddCircle(center, r, Track, 40);
            d.AddLine(center - new float2(r, 0), center + new float2(r, 0), Track);
            d.AddLine(center - new float2(0, r), center + new float2(0, r), Track);
            foreach (var box in Boxes)
            {
                var lo = center + box.Lo * scale;
                var hi = center + box.Hi * scale;
                if (hi.X - lo.X < .5f || hi.Y - lo.Y < .5f) continue;
                d.AddRectFilled(lo, hi, new ImColor8(155, 190, 215, 32));
                if (hi.X - lo.X >= 3 && hi.Y - lo.Y >= 3) d.AddRect(lo, hi, Track);
            }
            float best = .77f * em;
            bool overMap = ImGui.IsWindowHovered();
            var mouse = ImGui.GetMousePos();
            for (int i = 0; i < Items.Count; ++i)
            {
                var at = Points[i] = center + Points[i] * scale;
                var mount = Items[i].Part;
                d.AddLine(center + Project(mount.PositionVehicleAsmb - origin) * scale, at, Muted, .14f * em);
                if (!overMap) continue;
                float distance = (mouse - at).Length();
                if (distance < best) { best = distance; _hover = i; }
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
