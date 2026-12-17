using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The drive overlay (docs/rovers/integration.md, "HUD"): while a switched-on rover is controlled, a small movable window
/// low on the screen with the set speed bar (click or drag to set, wheel steps 0.5 m/s, right click zero), true and set
/// speed, motor rpm, steering and turn radius, and lamps. Drawn after the game's interface, so hidden with it; reads
/// the snapshot and the set speed only. Main thread.
/// </summary>
internal static class RoverHud
{
    /// <summary>The set speed requested by the bar or brake button this frame, for <see cref="RoverControl"/>.</summary>
    public static float? Clicked;

    /// <summary>Where the bar was last drawn (from the main window's corner: top and bottom row and its x middle) and its range, for tests; NaN before.</summary>
    public static float BarTop = float.NaN, BarBottom = float.NaN, BarX = float.NaN, BarRange = float.NaN;

    /// <summary>The brake button's centre relative to the main window, for pointer tests.</summary>
    public static float2 BrakeCentre;
    public static float2 ResetCentre;
    public static bool ResetVisible;

    /// <summary>Times the HUD was drawn, for tests.</summary>
    public static long Drawn;

    private static readonly ImColor8 Back = new(18, 22, 26, 200), Rim = new(120, 130, 140, 255), Forward = new(90, 200, 120, 255),
        Reverse = new(230, 170, 70, 255), Notch = new(230, 230, 230, 255), True = new(255, 255, 255, 255), Dim = new(110, 115, 120, 255),
        Lit = new(255, 210, 90, 255), Bad = new(240, 90, 80, 255);

    private static RoverRig? _rigFor;
    private static float _maxCurvature;

    /// <summary>Postfix on <c>Program.OnDrawUiViewports</c> (after the game's interface, only while it is drawn).</summary>
    public static void Draw()
    {
        try
        {
            ResetVisible = false;
            RoverResetPopup.Visible = false;
            if (RoverControl.Showing is not { } shown || shown.Rover.Rig is not { } rig) return;
            DrawFor(shown.Rover, rig, shown.Why);
        }
        catch (Exception ex)
        {
            RoverControl.Fault(ex);
        }
    }

    private static void DrawFor(RoverInstance rover, RoverRig rig, HudText.Blocked why)
    {
        if (!ReferenceEquals(rig, _rigFor))
        {
            _rigFor = rig;
            _maxCurvature = new Steering(rig.Wheels).MaxCurvature;
        }
        float em = ImGui.GetFontSize();
        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        // A fixed size, measured once per font size: values change, the window does not.
        if (em != _layoutFont)
        {
            _layoutFont = em;
            _layout = HudText.Measure(t => ImGui.CalcTextSize(t).X, em);
        }
        HudText.Layout layout = _layout;
        ImGuiStylePtr style = ImGui.GetStyle();
        var barSize = new float2(1.8f * em, 9 * em);
        float resetLabel = ImGui.CalcTextSize("RESET"u8).X;
        float resetWidth = resetLabel + layout.Gap * 0.4f;
        float content = MathF.Max(MathF.Max(barSize.X + em + layout.TextWidth, layout.LampsWidth),
            layout.ReasonWidth + layout.Gap + resetWidth);
        float line = ImGui.GetTextLineHeightWithSpacing();
        var windowSize = new float2(content + 2 * style.WindowPadding.X, barSize.Y + 2 * line + style.ItemSpacing.Y + 2 * style.WindowPadding.Y);
        HudPlace place = Place;
        float2 area = viewport.WorkPos, room = viewport.WorkSize;
        var byDefault = HudPlace.DefaultCorner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, viewport.Size.Y, GameSettings.GetGaugeScale(), em);
        Measures = new float3(viewport.Size.Y, GameSettings.GetGaugeScale(), em);
        if (place.Moved)
        {
            var (x, y) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            ImGui.SetNextWindowPos(new float2(x, y), ImGuiCond.Always);
            place.Moved = false;
        }
        ImGui.SetNextWindowSize(windowSize, ImGuiCond.Always);
        if (!ImGui.Begin("##pregame_rover_hud", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize
                | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            ImGui.End();
            return;
        }
        try
        {
            Drawn++;
            LastSize = ImGui.GetWindowSize();
            // Dragged away from the controls: the place follows, clamped fully on screen, saved once the mouse lets go.
            float2 corner = ImGui.GetWindowPos();
            var (cx, cy) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            // Only a real move (more than the window's pixel snapping) changes the kept place.
            // A drag needs the mouse held: a new screen size moves the default place, not the player.
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && (MathF.Abs(cx - corner.X) > 1 || MathF.Abs(cy - corner.Y) > 1)
                && place.From(corner.X, corner.Y, area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y))
            {
                _placeDirty = true;
                (cx, cy) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            }
            if (MathF.Abs(cx - corner.X) > 0.5f || MathF.Abs(cy - corner.Y) > 0.5f) ImGui.SetWindowPos(new float2(cx, cy), ImGuiCond.Always);
            PlaceX = place.X;
            PlaceY = place.Y;
            Corner = corner - viewport.Pos;
            if (_placeDirty && !ImGui.IsMouseDown(ImGuiMouseButton.Left)) SavePlace();
            RoverSnapshot? snap = rover.Latest;
            float top = rover.Keys.Top(rover.TopSpeed);
            float set = rover.Keys.SetSpeed;
            float speed = snap?.ForwardSpeed ?? 0;
            float motor = MotorSpeed(rig, snap, out float rpm);

            // The bar.
            float2 min = ImGui.GetCursorScreenPos();
            ImGui.InvisibleButton("##pregame_rover_speed_bar"u8, barSize);
            bool hovered = ImGui.IsItemHovered();
            var bar = new SpeedBar(min.Y, min.Y + barSize.Y, top);
            // For ui.pointer: from the main window's top left corner.
            BarTop = bar.Top - viewport.Pos.Y;
            BarBottom = bar.Bottom - viewport.Pos.Y;
            BarX = min.X + barSize.X / 2 - viewport.Pos.X;
            BarRange = top;
            ImGuiIOPtr io = ImGui.GetIO();
            if (ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left)) Clicked = bar.SpeedAt(io.MousePos.Y);
            else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Clicked = 0;
            else if (hovered && io.MouseWheel != 0)
                Clicked = Math.Clamp(set + MathF.Sign(io.MouseWheel) * DriveKeys.SpeedStep, -top, top);

            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float2 max = min + barSize;
            draw.AddRectFilled(min, max, Back, 3);
            float mid = bar.Middle, row = bar.RowOf(set);
            if (set != 0)
                draw.AddRectFilled(new float2(min.X + 3, MathF.Min(mid, row)), new float2(max.X - 3, MathF.Max(mid, row)), set > 0 ? Forward : Reverse);
            draw.AddRect(min, max, Rim, 3);
            draw.AddLine(new float2(min.X - 3, mid), new float2(max.X + 3, mid), Notch, 3);
            float mark = bar.RowOf(motor);
            draw.AddLine(new float2(min.X - 5, mark), new float2(max.X + 5, mark), True, 2);

            // Numbers in fixed columns, right-aligned; the steering dial under them.
            float labelX = max.X + em, valueRight = labelX + layout.TextWidth;
            float2 at = new(labelX, min.Y);
            float steer = rover.Keys.Steer;
            bool spot = (KeyHooks.Held & (DriveKey.SpinLeft | DriveKey.SpinRight)) != 0;
            Row(draw, ref at, valueRight, line, HudText.SpeedLabel, HudText.Speed(speed));
            Row(draw, ref at, valueRight, line, HudText.SetLabel, HudText.Speed(set));
            Row(draw, ref at, valueRight, line, HudText.MotorLabel, HudText.Rpm(rpm));
            Row(draw, ref at, valueRight, line, HudText.TurnLabel, HudText.Turn(spot, steer * _maxCurvature));
            SteeringArc(draw, at, em, steer);

            // Lamps in fixed slots under everything.
            var lamps = new float2(min.X, max.Y + style.ItemSpacing.Y);
            ImGui.SetCursorScreenPos(lamps);
            bool brake = (KeyHooks.Held & DriveKey.Brake) != 0 || (set == 0 && snap?.Park != ParkState.Moving);
            float pad = layout.Gap * 0.2f;
            if (ActionButton(draw, viewport.Pos, layout.LampWidths[0], pad, brake, "##pregame_rover_brake"u8,
                    "BRAKE"u8, "Set speed to zero"u8, out BrakeCentre))
                Clicked = 0;
            Lamps(draw, lamps, layout, rover, snap);
            // Why it does not drive, on its own line under the lamps, kept free when it does.
            if (why != HudText.Blocked.None) draw.AddText(new float2(lamps.X, lamps.Y + line), Bad, HudText.Reason(why));
            ResetVisible = rover.Recovery.CanReset(rover);
            if (ResetVisible)
            {
                ImGui.SetCursorScreenPos(new float2(lamps.X + content - resetWidth, lamps.Y + line));
                if (ActionButton(draw, viewport.Pos, resetLabel, pad, false, "##pregame_rover_reset"u8,
                        "RESET"u8, "Choose where to drop the rover back onto its wheels"u8, out ResetCentre))
                    RoverResetPopup.Open(rover.Vehicle);
            }
            RoverResetPopup.Draw(rover, viewport, ResetCentre);
            LastReason = why;
            ImGui.SetCursorScreenPos(lamps);
            ImGui.Dummy(new float2(content, 2 * line));
        }
        finally
        {
            ImGui.End();
        }
    }

    private static float _layoutFont = -1;
    private static HudPlace? _place;
    private static bool _placeDirty;

    /// <summary>The settings file the HUD's place is kept in.</summary>
    public static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "pre-game", "settings.json");

    private static HudPlace Place => _place ??= HudPlace.Load(SettingsPath);

    /// <summary>The place last drawn at, as fractions of the screen's room (tests).</summary>
    public static float PlaceX = float.NaN, PlaceY = float.NaN;

    /// <summary>Where the HUD was drawn last (pixels from the game window's top left), for the harness.</summary>
    public static float2 Corner;

    /// <summary>Screen height, gauge scale and font size the default place was worked out with, for the harness.</summary>
    public static float3 Measures;

    /// <summary>Back to the default place (the mod's menu, rover.hud).</summary>
    public static void ResetPlace()
    {
        Place.Reset();
        SavePlace();
    }

    private static void SavePlace()
    {
        _placeDirty = false;
        try { Place.Save(SettingsPath); }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }
    private static HudText.Layout _layout;

    /// <summary>The HUD window's size last drawn, for tests (it must not change with its values).</summary>
    public static float2 LastSize;

    /// <summary>The reason the HUD showed last (for <c>rover.state</c> and the HUD scenario).</summary>
    public static HudText.Blocked LastReason;

    private static void Row(ImDrawListPtr draw, ref float2 at, float valueRight, float line, string label, string value)
    {
        draw.AddText(at, Notch, label);
        draw.AddText(new float2(valueRight - ImGui.CalcTextSize(value).X, at.Y), True, value);
        at.Y += line;
    }

    // The motors' own speed along the tread, m/s with the rover's sign, and their rpm.
    private static float MotorSpeed(RoverRig rig, RoverSnapshot? snap, out float rpm)
    {
        rpm = 0;
        if (snap == null) return 0;
        float sum = 0, spin = 0;
        int n = 0;
        var wheels = rig.Wheels;
        for (int i = 0; i < wheels.Length && i < snap.SpinRate.Length; i++)
        {
            if (wheels[i].Motor is null) continue;
            sum += MathF.Abs(snap.SpinRate[i]) * wheels[i].Wheel.Radius;
            spin += MathF.Abs(snap.SpinRate[i]);
            n++;
        }
        if (n == 0) return snap.ForwardSpeed;
        rpm = spin / n * 60 / (2 * MathF.PI);
        return MathF.Sign(snap.ForwardSpeed) * sum / n;
    }

    // Half a dial: the needle at the steering share, left to right.
    private static void SteeringArc(ImDrawListPtr draw, float2 at, float em, float steer)
    {
        var centre = at + new float2(3 * em, 1.5f * em);
        float r = 1.3f * em;
        for (int k = 0; k < 12; k++)
        {
            float a0 = MathF.PI * (1 + k / 12f), a1 = MathF.PI * (1 + (k + 1) / 12f);
            draw.AddLine(centre + r * new float2(MathF.Cos(a0), MathF.Sin(a0)), centre + r * new float2(MathF.Cos(a1), MathF.Sin(a1)), Rim, 1.5f);
        }
        float a = MathF.PI * 1.5f + Math.Clamp(steer, -1, 1) * MathF.PI * 0.5f;
        draw.AddLine(centre, centre + r * new float2(MathF.Cos(a), MathF.Sin(a)), Lit, 2.5f);
    }

    // Slip lamp: lit above 0.3 and off again below 0.2, only while a wheel turns or the rover moves (at rest the slip ratio means nothing).
    private const float SlipOn = 0.3f, SlipOff = 0.2f, SlipMinSpeed = 0.1f;
    private static bool _slipLit;

    private static bool ActionButton(ImDrawListPtr draw, float2 viewportPos, float labelWidth, float pad, bool lit,
        ImString id, ImString label, ImString tooltip, out float2 centre)
    {
        float2 at = ImGui.GetCursorScreenPos();
        var size = new float2(labelWidth + 2 * pad, ImGui.GetTextLineHeight());
        centre = at + size * 0.5f - viewportPos;
        bool clicked = ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetItemTooltip(tooltip);
        draw.AddRectFilled(at, at + size, Back, 3);
        draw.AddRect(at, at + size, hovered ? Notch : Rim, 3);
        draw.AddText(at + new float2(pad, 0), lit ? Lit : Notch, label);
        return clicked;
    }

    private static void Lamps(ImDrawListPtr draw, float2 at, HudText.Layout layout, RoverInstance rover, RoverSnapshot? snap)
    {
        float slip = 0, tread = 0;
        int touching = snap?.WheelsTouching ?? 0, wheels = snap?.Wheels.Length ?? 0;
        if (snap != null)
        {
            ReadOnlySpan<WheelMount> mounts = rover.Rig is { } r ? r.Wheels : default;
            for (int i = 0; i < snap.Wheels.Length; i++)
            {
                if (snap.Wheels[i].Load > 0) slip = MathF.Max(slip, MathF.Abs(snap.Wheels[i].Slip));
                if (i < mounts.Length && i < snap.SpinRate.Length) tread = MathF.Max(tread, MathF.Abs(snap.SpinRate[i]) * mounts[i].Wheel.Radius);
            }
        }
        bool moving = snap != null && (MathF.Abs(snap.ForwardSpeed) >= SlipMinSpeed || tread >= SlipMinSpeed);
        _slipLit = moving && (_slipLit ? slip > SlipOff : slip > SlipOn);
        DrivePower? power = RoverControl.PowerOfRover(rover);
        // The clock lamp only while our hold really slows the speed the player chose.
        double pace = RoverControl.Pace;
        bool limiting = double.IsFinite(pace) && Universe.SimulationSpeed > pace;
        float x = at.X + layout.LampWidths[0] + layout.Gap;
        Lamp(draw, ref x, at.Y, layout, 1, "SLIP", _slipLit ? Lit : Dim);
        Lamp(draw, ref x, at.Y, layout, 2, HudText.Air(wheels - touching), touching < wheels ? Lit : Dim);
        Lamp(draw, ref x, at.Y, layout, 3, HudText.Power(power?.Charge ?? float.NaN), power is { Out: true } ? Bad : power != null && power.Charge < 0.1f ? Lit : Dim);
        Lamp(draw, ref x, at.Y, layout, 4, HudText.Clock(limiting ? pace : double.NaN), limiting ? Lit : Dim);
    }

    private static void Lamp(ImDrawListPtr draw, ref float x, float y, HudText.Layout layout, int slot, string text, ImColor8 colour)
    {
        draw.AddText(new float2(x, y), colour, text);
        x += layout.LampWidths[slot] + layout.Gap;
    }
}
