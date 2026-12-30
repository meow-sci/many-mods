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
        private static readonly ImColor8 CompressionColor = new(255, 145, 110, 255), ReboundColor = new(199, 156, 255, 255);
        private static readonly ImColor8 Empty = new(201, 209, 215, 255), Caption = new(10, 17, 24, 255);
        private enum Channel { Spring, Damping, Compression, Rebound }
        private static readonly HudHandles Handles = new();
        private static readonly List<(Part Part, Leg Leg)> Items = [];
        private static readonly List<float2> Points = [];
        private static Vehicle? _previous;
        private static Lean _lean;
        private static bool _vertical;
        private static int _hover;
        private static uint? _selected;
        private static bool _masterSelected;
        private static float2 _select, _firstMarker, _resetLeg, _compression, _rebound;
        private static float2 _spring, _damping, _masterRow, _grid, _reset;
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
            masterRow = Point(_masterRow), masterSelected = _masterSelected, grid = Point(_grid), reset = Point(_reset),
            mods = Center(Menu.ModsHeader), menu = Center(Menu.ModHeader),
            settingsItem = Point(Mod.SettingsPoint), hudItem = Point(Mod.HudPoint), menuOpen = Menu.LastFrameOpen
        };

        internal static void Draw()
        {
            Items.Clear();
            Points.Clear();
            _hover = -1;
            _resetLeg = _spring = _damping = _compression = _rebound = _grid = _select = default;
            var v = KSA.Program.ControlledVehicle;
            var view = ImGui.GetMainViewport();
            _viewport = view.Pos;
            if (!Mod.HudEnabled || KSA.Program.EditorFlag || !KSA.Program.DrawUI || v == null || v.IsDisposed ||
                KSA.Program.MainViewport.Mode == CameraMode.Map || KSA.Program.IsModalOpen() || KSA.Program.ConsoleWindow.IsOpen)
            {
                ClearSelection();
                _previous = null;
                return;
            }
            foreach (Part part in v.Parts.Parts)
                if (Legs.TryGetValue(part, out var leg)) Items.Add((part, leg));
            if (Items.Count == 0) { ClearSelection(); _previous = null; return; }

            if (_previous != v) ClearSelection();
            int chosen = -1;
            for (int i = 0; i < Items.Count; ++i)
                if (_selected == Items[i].Part.InstanceId) chosen = i;
            if (chosen == -1) _selected = null;
            const float compact = 13.18f;
            bool showMaster = _masterSelected;
            float chrome = compact + (chosen >= 0 ? 6.68f : showMaster ? 4.28f : 0);
            _width = Handles.Layout.Width;
            _em = Math.Min(Math.Min(ImGui.GetFontSize(), view.WorkSize.X / 78) * Handles.Scale,
                Math.Min(view.WorkSize.X / _width, view.WorkSize.Y / (chrome + 2)));
            if (_em < 1) return;
            float rows = Math.Clamp(MathF.Floor((view.WorkSize.Y * .82f / _em - chrome) / RowHeight), 1, 7);
            float visible = Math.Min(Items.Count, rows);
            float height = chrome + visible * RowHeight;
            float2 size = new(MathF.Floor(_width * _em), MathF.Floor(height * _em));
            // Opening details grows the bottom edge without shifting the map or rows under the pointer.
            float compactHeight = MathF.Floor((compact + visible * RowHeight) * _em);
            var room = view.WorkSize - new float2(size.X, compactHeight);
            var corner = Handles.Position(room);
            corner.Y = Math.Min(corner.Y, view.WorkSize.Y - size.Y);
            ImGui.SetNextWindowPos(view.WorkPos + corner);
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
                if (chosen >= 0 || showMaster) Details(draw, v, chosen, 13.06f + visible * RowHeight);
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
                ClearSelection();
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
            float column = (width - 8.3f) * .5f;
            Text(d, At(4.66f, 8.98f), .83f * em, Muted, "LEG   STROKE    kN"u8, 7.88f * em);
            Text(d, At(8.8f + column, 8.98f), .8f * em, Muted, "SETTINGS"u8, 2 * column * em);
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
                !v.IsControllable ? "Full vehicle control required"u8 :
                _selected != null || _masterSelected ? "Click again to close"u8 : "Select a leg or master to tune"u8, (_width - 3) * em);
        }

        private static void Row(ImDrawListPtr d, Vehicle v, int i, float2 pos, float width, float column)
        {
            float em = _em;
            var size = new float2(width, RowHeight - .15f) * em;
            bool hot = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(pos, pos + size);
            if (hot)
            {
                _hover = i;
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Select(i);
            }
            bool selected = i < 0 ? _masterSelected : _selected == Items[i].Part.InstanceId;
            d.AddRectFilled(pos, pos + size, hot || selected ? Track : Tile, .2f * em);
            if (selected) d.AddRectFilled(pos, pos + new float2(.13f * em, size.Y), Gold, .06f * em);
            var mid = pos + new float2(0, size.Y / 2);
            var master = VesselValues(v);
            var grid = mid + new float2(8.12f * em, 0);
            float cell = column * em;
            if (i < 0)
            {
                _masterRow = mid + new float2(4 * em, 0) - _viewport;
                Text(d, mid + new float2(4 * em, 0), 1.04f * em, selected ? Gold : Ink, "MASTER"u8, 8 * em);
                Capsule(d, grid, cell, Channel.Spring, master.Spring, false);
                Capsule(d, grid + new float2(cell, 0), cell, Channel.Damping, master.Damping, false);
                if (hot) ImGui.SetTooltip("Vessel limits for spring and damping. Click to edit."u8);
                return;
            }
            {
                if (i == 0) _select = mid + new float2(4 * em, 0) - _viewport;
                if (i == 0) _grid = grid + new float2(cell * .5f, -.46f * em) - _viewport;
                var leg = Items[i].Leg;
                float stroke = Math.Clamp(leg.Shown / Mod.Tuning.TravelM, 0, 1);
                float rating = Mod.Tuning.CrashMPa * 1e6f * Mod.Tuning.LoadAreaM2 * MathF.Pow((float)Items[i].Part.Scale.X, 2);
                float force = Math.Clamp(leg.Load / rating, 0, 1);
                Text(d, mid + new float2(.76f * em, 0), em, selected ? Gold : Ink, $"{i + 1}", 1.3f * em);
                Text(d, mid + new float2(3.04f, -.18f) * em, .92f * em, Ink, $"{stroke * 100:F0}%", 3.2f * em);
                Text(d, mid + new float2(6.26f, -.18f) * em, .92f * em, Ink, $"{leg.Load / 1000:F1}", 3.25f * em);
                Bar(d, mid + new float2(1.62f, .51f) * em, em * 2.9f, stroke);
                Bar(d, mid + new float2(4.69f, .51f) * em, em * 3.12f, force);
                if (hot && ImGui.GetMousePos().X < pos.X + 8 * em)
                    ImGui.SetTooltip($"Leg {i+1}    Peak {leg.PeakLoad/1000:F1} kN\nTravel {leg.Shown * Items[i].Part.Scale.X * 1000:F0} mm    Rating {rating / 1000:F1} kN");
                var trim = leg.Control.Requested;
                var value = trim.Resolve(master);
                var top = grid - new float2(0, .46f * em);
                var bottom = grid + new float2(0, .46f * em);
                var across = new float2(cell, 0);
                Capsule(d, top, cell, Channel.Spring, value.Spring, trim.Spring != Trim.Linked);
                Capsule(d, top + across, cell, Channel.Damping, value.Damping, trim.Damping != Trim.Linked);
                Capsule(d, bottom, cell, Channel.Compression, value.Compression, trim.Compression != Trim.Linked);
                Capsule(d, bottom + across, cell, Channel.Rebound, value.Rebound, trim.Rebound != Trim.Linked);
                if (hot && ImGui.GetMousePos().X >= pos.X + 8 * em)
                    ImGui.SetTooltip("S  Spring      D  Damping\nC  Compression R  Rebound\nGold = override. Full bar = 200%%. Click to edit."u8);
            }
        }

        private static ImColor8 Color(Channel channel) => channel switch
        {
            Channel.Spring => SpringColor,
            Channel.Damping => DamperColor,
            Channel.Compression => CompressionColor,
            _ => ReboundColor
        };

        private static void Capsule(ImDrawListPtr d, float2 mid, float width, Channel channel, float value, bool overridden)
        {
            var color = Color(channel);
            float em = _em;
            Text(d, mid + new float2(.42f * em, 0), .83f * em, color, channel switch
            {
                Channel.Spring => "S"u8,
                Channel.Damping => "D"u8,
                Channel.Compression => "C"u8,
                _ => "R"u8
            }, .72f * em);
            float radius = .39f * em;
            var lo = mid + new float2(.86f * em, -radius);
            var hi = mid + new float2(width - .1f * em, radius);
            d.AddRectFilled(lo, hi, Empty, radius);
            if (value > 0)
            {
                // The capsule and slider share a fixed 0–200% scale, even under a lower master.
                d.PushClipRect(lo, new float2(lo.X + (hi.X - lo.X) * value * .5f, hi.Y), true);
                d.AddRectFilled(lo, hi, overridden ? Gold : color, radius);
                d.PopClipRect();
            }
            if (overridden) d.AddRect(lo, hi, Gold, radius);
            Text(d, (lo + hi) * .5f, .78f * em, Caption, $"{value * 100:F0}%", hi.X - lo.X - .15f * em);
        }

        private static void Bar(ImDrawListPtr d, float2 at, float width, float fill)
        {
            float h = Math.Max(1, .13f * _em);
            d.AddRectFilled(at, at + new float2(width, h), Track);
            if (fill > 0) d.AddRectFilled(at, at + new float2(fill * width, h), fill > .9f ? Red : Teal);
        }

        private static void Slider(ImDrawListPtr d, Vehicle v, int i, Channel channel, float y)
        {
            float em = _em;
            bool master = i < 0;
            var ceiling = master ? new Trim(2, 2) : VesselValues(v);
            var values = master ? VesselValues(v) : Items[i].Leg.Control.Requested;
            var (desired, cap) = channel switch
            {
                Channel.Spring => (values.Spring, ceiling.Spring),
                Channel.Damping => (values.Damping, ceiling.Damping),
                Channel.Compression => (values.Compression, values.Resolve(ceiling).Damping),
                _ => (values.Rebound, values.Resolve(ceiling).Damping)
            };
            bool linked = desired == Trim.Linked;
            float value = linked ? cap : Math.Min(desired, cap);
            var color = Color(channel);
            Text(d, At(3.64f, y), .91f * em, color, channel switch
            {
                Channel.Spring => "SPRING"u8,
                Channel.Damping => "DAMPING"u8,
                Channel.Compression => "COMPRESSION"u8,
                _ => "REBOUND"u8
            }, 5.9f * em);
            var mid = At(6.85f, y);
            float width = (_width - 7.91f) * em;
            float2 start = mid + new float2(.38f * em, 0);
            float length = width - 3.65f * em;
            var center = start + new float2(.5f * length, 0) - _viewport;
            switch (channel)
            {
                case Channel.Spring: _spring = center; break;
                case Channel.Damping: _damping = center; break;
                case Channel.Compression: _compression = center; break;
                case Channel.Rebound: _rebound = center; break;
            }

            bool held = false, over = false;
            if (v.IsControllable)
            {
                ImGui.SetCursorScreenPos(mid - new float2(0, .56f * em));
                ImGui.PushID((int)channel);
                ImGui.InvisibleButton("value"u8, new float2(width, 1.12f * em));
                ImGui.PopID();
                held = ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
                over = ImGui.IsItemHovered();
                float wheel = ImGui.GetIO().MouseWheel;
                bool reset = over && ImGui.IsMouseClicked(ImGuiMouseButton.Right);
                if (reset || held || over && wheel != 0 && ImGui.GetIO().KeyCtrl)
                {
                    float request = held ? 2 * (ImGui.GetMousePos().X - start.X) / length : value + .01f * MathF.Sign(wheel);
                    request = reset ? (master ? 1 : Trim.Linked) : Math.Clamp(MathF.Round(request * 100) / 100, 0, cap);
                    var next = channel switch
                    {
                        Channel.Spring when reset => values with { Spring = request },
                        Channel.Damping when reset => values with { Damping = request },
                        Channel.Spring => values.Set(true, request, ceiling),
                        Channel.Damping => values.Set(false, request, ceiling),
                        Channel.Compression => values with { Compression = request },
                        _ => values with { Rebound = request }
                    };
                    if (next != values)
                    {
                        if (master) Masters.GetValue(v, static _ => new Master()).Values = next;
                        else Items[i].Leg.Control.Requested = next;
                        _wake = v;
                    }
                }
                if (over || held)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    string effect = channel switch
                    {
                        Channel.Spring => "Spring sets resting height.",
                        Channel.Damping => "Damping limits compression and rebound.",
                        Channel.Compression => "Resists shortening on touchdown.",
                        _ => "Resists extension after compression."
                    };
                    string parent = channel is Channel.Compression or Channel.Rebound ? "leg damping" : "master";
                    string hint = master ? "Vessel limit. Right-click for 100%%." :
                        linked ? $"Following {parent}. Drag to override." :
                        $"Override {desired * 100:F0}%%. Right-click to follow {parent}.";
                    ImGui.SetTooltip($"{effect}\n{hint}\nLimit {cap * 100:F0}%%. Ctrl+wheel for 1%%.");
                }
            }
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
            Text(d, end + new float2(1.7f * em, 0), .9f * em, v.IsControllable ? color : Dim, $"{value * 100:F0}%", 2.7f * em);
        }

        private static float2 Project(double3 p) => new((float)-p.Z, (float)-p.Y);

        private static void ClearSelection()
        {
            _masterSelected = false;
            _selected = null;
        }

        private static void Select(int i)
        {
            if (i < 0)
            {
                _masterSelected = !_masterSelected;
                _selected = null;
                return;
            }
            _masterSelected = false;
            uint id = Items[i].Part.InstanceId;
            _selected = _selected == id ? null : id;
        }

        private static void Details(ImDrawListPtr d, Vehicle v, int i, float y)
        {
            float em = _em;
            d.AddLine(At(.6f, y), At(_width - .6f, y), Track);
            if (i < 0)
            {
                Text(d, At(3.64f, y + .96f), em, Gold, "MASTER"u8, 5.9f * em);
                Text(d, At((_width + 6) * .5f, y + .96f), .84f * em, Muted, "Vessel limits"u8, 9 * em);
            }
            else
            {
                Text(d, At(2.33f, y + .98f), em, Gold, $"LEG {i+1}", 3.4f * em);
                Text(d, At((_width - 1.4f) * .5f, y + .98f), .9f * em, Ink, $"Peak {Items[i].Leg.PeakLoad / 1000:F1} kN", 5.8f * em);
                var reset = At(_width - 6.5f, y + .3f);
                var hit = new float2(5.9f, 1.33f) * em;
                _resetLeg = reset + hit * .5f - _viewport;
                ImGui.SetCursorScreenPos(reset);
                if (ImGui.InvisibleButton("reset-leg"u8, hit) && v.IsControllable)
                {
                    Items[i].Leg.Control.Requested = Trim.Follow;
                    _wake = v;
                }
                d.AddRectFilled(reset, reset + hit, ImGui.IsItemHovered() ? Track : Tile, .2f * em);
                Text(d, reset + hit * .5f, .86f * em, v.IsControllable ? Ink : Dim, "Reset leg"u8, 5.4f * em);
                ImGui.SetItemTooltip("Link this leg to both masters and clear valve overrides."u8);
            }
            ImGui.PushID(i + 1);
            try
            {
                Slider(d, v, i, Channel.Spring, y + 2.31f);
                Slider(d, v, i, Channel.Damping, y + 3.51f);
                if (i < 0) return;
                Slider(d, v, i, Channel.Compression, y + 4.71f);
                Slider(d, v, i, Channel.Rebound, y + 5.91f);
            }
            finally { ImGui.PopID(); }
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
