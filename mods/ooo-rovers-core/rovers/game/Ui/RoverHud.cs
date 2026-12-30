using System.Diagnostics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The drive overlay (docs/rovers/integration.md, "HUD"): while controlling a rover, on the ground or in flight, a movable
/// translucent gauge with a throttle (click or drag to set, wheel steps 0.5 m/s, right click zero), true and set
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
    public static float2 TelemetryCentre;
    public static float2 ClutterCentre;
    public static float2 InfoCentre, SettingsCentre;
    public static float2 DriveModeCentre;
    public static float2 PowerCentre;
    public static float2 CrabLeftCentre, CrabRightCentre, SpinLeftCentre, SpinRightCentre;
    public static bool ResetVisible;

    internal readonly record struct AidVisual(float2 Min, float2 Max, float2 Dot, float LabelLeft, float LabelRight,
        uint Fill, uint DotColor, int Level);
    internal static readonly AidVisual[] AidButtons = new AidVisual[3];
    internal static DriveAids AidEffective, AidActive;
    internal static float AidPadding, AidDotRadius;
    private static readonly ImColor8 AidDisabledFill = new(255, 128, 128, 58),
        AidDisabledHover = new(255, 148, 148, 94), AidIdleDot = new(168, 174, 180, 220),
        AidBarOn = new(104, 235, 150, 255), AidBarOff = new(139, 147, 155, 210);

    /// <summary>Times the HUD was drawn, for tests.</summary>
    public static long Drawn;

    /// <summary>The rover the HUD was drawn for in the game's last interface frame, or null (tests).</summary>
    public static RoverInstance? DrawnFor;

    internal static readonly ImColor8 Panel = new(0, 0, 0, 158), Track = new(228, 236, 244, 62),
        ButtonFill = new(255, 255, 255, 24), ActiveFill = new(255, 196, 65, 44), Ink = new(250, 252, 255, 255),
        Muted = new(203, 215, 225, 255), Forward = new(99, 233, 209, 255),
        Lit = new(255, 210, 90, 255), Dim = new(186, 200, 212, 155);

    private static readonly ImColor8 Reverse = new(255, 186, 100, 255), Bad = new(255, 148, 124, 255);

    /// <summary>Postfix on <c>Program.OnDrawUiViewports</c> (after the game's interface, only while it is drawn).</summary>
    public static void Draw()
    {
        try
        {
            ResetVisible = false;
            DrawnFor = null;
            RoverResetPopup.Visible = false;
            if (RoverControl.Showing is not { } shown || shown.Rover.Rig is not { } rig)
            {
                AidEffective = AidActive = DriveAids.None;
                KeyHooks.ClearHudSpin();
                RoverViews.Layout.Avoid(CameraGroup.Rover, null);
                if (RoverTelemetryHud.Displayed != null) RoverTelemetryHud.ResetReadings();
                return;
            }
            RoverTelemetryHud.UpdateFor(shown.Rover, rig);
            DrawFor(shown.Rover, rig, shown.Why);
            RoverTelemetryHud.Draw(shown.Rover, rig);
            RoverHotkeys.Draw(shown.Rover.SteerKeys, Corner, LastSize, Measures.Z);
            RoverViews.DrawWindows();
        }
        catch (Exception ex)
        {
            KeyHooks.ClearHudSpin();
            RoverViews.Clear();
            RoverControl.Fault(ex);
        }
    }

    private static void DrawFor(RoverInstance rover, RoverRig rig, HudText.Blocked why)
    {
        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        HudPlace place = Place;
        var resize = _resize ??= new HudResize(place.Scale);
        float requestedEm = ImGui.GetFontSize() * resize.Scale;
        float2 area = viewport.WorkPos, room = viewport.WorkSize;
        float widthLimit = room.X;
        // At the ordinary default size on narrow screens, preserve the clear centred rover beside the navball.
        if (!place.Chosen)
        {
            float defaultLimit = MathF.Max(room.X / 3, room.X / 2 - HudPlace.RoverHalfWidth * viewport.Size.Y - .6f * ImGui.GetFontSize());
            widthLimit = MathF.Min(room.X, defaultLimit * MathF.Max(1, resize.Scale));
        }
        if (requestedEm != _layoutRequestedFont || widthLimit != _layoutMaxWidth || room.Y != _layoutMaxHeight)
        {
            _layout = HudText.Fit(static (text, size) => ImGui.GetFont().CalcTextSizeA(size, float.MaxValue, 0, text).X,
                requestedEm, widthLimit, room.Y);
            (_layoutRequestedFont, _layoutMaxWidth, _layoutMaxHeight) = (requestedEm, widthLimit, room.Y);
        }
        HudText.Layout layout = _layout;
        float em = layout.Em;
        var windowSize = new float2(layout.Width, layout.Height);
        float gaugeScale = GameSettings.GetGaugeScale();
        var byDefault = HudPlace.DefaultCorner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, viewport.Size.Y, gaugeScale, em);
        Measures = new float3(viewport.Size.Y, gaugeScale, em);
        if (place.Moved)
        {
            var (x, y) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            ImGui.SetNextWindowPos(new float2(x, y), ImGuiCond.Always);
            place.Moved = false;
        }
        ImGui.SetNextWindowSize(windowSize, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(layout.Gap));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool visible = ImGui.Begin("##ooo-rovers-core_rover_hud"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing);
        // Restore the game's style before any tooltip or the reset popup opens.
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        if (!visible)
        {
            KeyHooks.ClearHudSpin();
            ImGui.End();
            return;
        }
        try
        {
            Drawn++;
            DrawnFor = rover;
            LastSize = ImGui.GetWindowSize();
            // Dragged away from the controls: the place follows, clamped fully on screen, saved once the mouse lets go.
            float2 corner = ImGui.GetWindowPos();
            var (cx, cy) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            // Only a real move (more than the window's pixel snapping) changes the kept place.
            // A drag needs the mouse held: a new screen size moves the default place, not the player.
            if (!resize.Dragging && ImGui.IsMouseDown(ImGuiMouseButton.Left) && (MathF.Abs(cx - corner.X) > 1 || MathF.Abs(cy - corner.Y) > 1)
                && place.From(corner.X, corner.Y, area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y))
            {
                _placeDirty = true;
                (cx, cy) = place.Corner(area.X, area.Y, room.X, room.Y, windowSize.X, windowSize.Y, byDefault);
            }
            if (MathF.Abs(cx - corner.X) > 0.5f || MathF.Abs(cy - corner.Y) > 0.5f) ImGui.SetWindowPos(new float2(cx, cy), ImGuiCond.Always);
            PlaceX = place.X;
            PlaceY = place.Y;
            Corner = corner - viewport.Pos;
            RoverViews.Layout.Avoid(CameraGroup.Rover, new CameraRect(new System.Numerics.Vector2(corner.X, corner.Y),
                new System.Numerics.Vector2(LastSize.X, LastSize.Y)));
            if (_placeDirty && !ImGui.IsMouseDown(ImGuiMouseButton.Left)) SavePlace();
            RoverSnapshot? snap = rover.Latest;
            int assist = CrabAssist.Direction(rover);
            float top = rover.Keys.Top(rover.TopSpeed);
            float set = assist == 0 ? rover.Keys.SetSpeed : CrabAssist.Speed(rover);
            float speed = rover.ShownSpeed;
            float motor = MotorSpeed(rig, snap, out float rpm);

            var draw = ImGui.GetWindowDrawList();
            var origin = ImGui.GetCursorScreenPos();
            var body = origin + new float2(layout.BarWidth + layout.Gap, 0);
            bool car = rover.DriveMode == DriveMode.Car;
            ImGui.SetCursorScreenPos(body + new float2(layout.ModeLeft, layout.ModeTop));
            if (ActionButton(draw, viewport.Pos, new float2(layout.ModeWidth, layout.ModeHeight), layout.ModeFont, car,
                    "##ooo-rovers-core_rover_drive_mode"u8, car ? "CAR"u8 : "STICKY"u8,
                    car ? "Car coasts when W/S are released. Click for Sticky."u8
                        : "Sticky holds the set speed when W/S are released. Click for Car."u8, out DriveModeCentre))
            {
                rover.DriveMode = car ? DriveMode.Sticky : DriveMode.Car;
                set = assist == 0 ? rover.Keys.SetSpeed : CrabAssist.Speed(rover);
            }
            ClutterButton(draw, body + new float2(layout.InfoLeft, layout.LowerIconTop), viewport.Pos, layout.PowerButtonSide);
            SettingsButton(draw, body + new float2(layout.PowerLeft, layout.LowerIconTop), viewport.Pos, layout.PowerButtonSide);
            ImGui.SetCursorScreenPos(body + new float2(layout.InfoLeft, layout.PowerTop));
            if (ActionButton(draw, viewport.Pos, new float2(layout.PowerButtonSide), .7f * em, RoverHotkeys.Open,
                    "##ooo-rovers-core_rover_hotkeys"u8, "i"u8, "Show rover controls and status guide"u8, out InfoCentre))
                RoverHotkeys.Open = !RoverHotkeys.Open;
            draw.AddCircle(InfoCentre + viewport.Pos, .36f * layout.PowerButtonSide, RoverHotkeys.Open ? Lit : Muted,
                20, MathF.Max(1, .06f * em));
            PowerButton(draw, body + new float2(layout.PowerLeft, layout.PowerTop), viewport.Pos, layout.PowerButtonSide, rover);
            var accent = set < 0 ? Reverse : Forward;
            ImGui.SetCursorScreenPos(origin);
            Throttle(draw, origin, layout, viewport.Pos, top, set, motor, accent);
            Readouts(draw, body, layout, rover, why, speed, set, rpm, accent, assist);
            Lamps(draw, body + new float2(0, layout.StatusTop), layout, rover, snap);

            bool brake = (KeyHooks.Held & DriveKey.Brake) != 0 || (!rover.Coasting && set == 0 && snap?.Park != ParkState.Moving);
            var actions = body + new float2(0, layout.BodyHeight - layout.ButtonHeight);
            float actionGap = layout.ActionGap, side = layout.ButtonHeight;
            ImGui.SetCursorScreenPos(actions);
            if (ActionButton(draw, viewport.Pos, layout, layout.BrakeWidth, brake, "##ooo-rovers-core_rover_brake"u8,
                    "BRAKE"u8, "Set speed to zero"u8, out BrakeCentre))
                Clicked = 0;
            var icons = actions + new float2(layout.BrakeWidth + actionGap, 0);
            ImGui.SetCursorScreenPos(icons);
            bool spinLeft = SpinButton(draw, viewport.Pos, side, rover, why, -1, "##spin_left"u8, out SpinLeftCentre);
            ImGui.SetCursorScreenPos(icons + new float2(side + actionGap, 0));
            bool spinRight = SpinButton(draw, viewport.Pos, side, rover, why, 1, "##spin_right"u8, out SpinRightCentre);
            if (!spinLeft && !spinRight) KeyHooks.ClearHudSpin();
            ImGui.SetCursorScreenPos(icons + new float2(2 * (side + actionGap), 0));
            CrabButton(draw, viewport.Pos, side, rover, why, -1, "##crab_left"u8, out CrabLeftCentre);
            ImGui.SetCursorScreenPos(icons + new float2(3 * (side + actionGap), 0));
            CrabButton(draw, viewport.Pos, side, rover, why, 1, "##crab_right"u8, out CrabRightCentre);
            ImGui.SetCursorScreenPos(icons + new float2(4 * (side + actionGap), 0));
            RoverViews.Eye(draw, viewport.Pos, side, rover);
            var forceDivider = body + new float2(layout.ForceOffset - layout.Gap * .5f, 0);
            var aidDivider = body + new float2(layout.AidOffset - layout.Gap * .5f, 0);
            var dividerHeight = new float2(0, layout.DividerHeight);
            draw.AddLine(forceDivider, forceDivider + dividerHeight, Track);
            draw.AddLine(aidDivider, aidDivider + dividerHeight, Track);
            RoverTelemetryHud.DrawForceSummary(draw, body + new float2(layout.ForceOffset, 0), em);
            DrawAidButtons(draw, viewport.Pos, body, layout, rover, why, snap, assist);
            DrawGrip(draw, body + new float2(layout.AidOffset + layout.AidWidth + layout.GripGutter - .12f * em, 0), em);
            var utilities = actions + new float2(layout.ForceOffset, 0);
            ImGui.SetCursorScreenPos(utilities);
            if (ActionButton(draw, viewport.Pos, layout, layout.ForceWidth, RoverTelemetryHud.Visible, "##ooo-rovers-core_rover_telem"u8,
                    "TELEM"u8, "Toggle the rover telemetry HUD"u8, out TelemetryCentre))
                RoverTelemetryHud.Toggle();
            if (resize.Draw(draw, em, viewport.Pos))
            {
                place.Scale = resize.Scale;
                SavePlace();
            }
            var hudTop = ImGui.GetWindowPos();
            RoverResetPopup.Draw(rover, viewport, ResetCentre.X + viewport.Pos.X, hudTop, LastSize.Y, em);
            RoverViews.DrawPopup(rover, viewport, hudTop, LastSize.Y, em);
            LastReason = why;
        }
        finally
        {
            ImGui.End();
        }
    }

    private static float _layoutRequestedFont = -1, _layoutMaxWidth, _layoutMaxHeight;
    private static HudPlace? _place;
    private static HudResize? _resize;
    private static bool _placeDirty;

    /// <summary>The settings file the HUD's place is kept in.</summary>
    public static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-rovers-core", "settings.json");

    private static HudPlace Place => _place ??= HudPlace.Load(SettingsPath);
    internal static float TelemetryScale => Place.TelemetryScale;
    internal static float Scale => _resize?.Scale ?? Place.Scale;
    internal static float2 ResizeGrip => _resize?.Grip ?? default;

    internal static void SaveTelemetryScale(float scale)
    {
        Place.TelemetryScale = scale;
        SavePlace();
    }

    /// <summary>The place last drawn at, as fractions of the screen's room (tests).</summary>
    public static float PlaceX = float.NaN, PlaceY = float.NaN;

    /// <summary>Where the HUD was drawn last (pixels from the game window's top left), for the harness.</summary>
    public static float2 Corner;

    /// <summary>Screen height, gauge scale and font size the default place was worked out with, for the harness.</summary>
    public static float3 Measures;

    /// <summary>Back to the default place (the OutOfOptions window, rover.hudReset).</summary>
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

    private static void Throttle(ImDrawListPtr draw, float2 at, HudText.Layout layout, float2 viewportPos,
        float top, float set, float motor, ImColor8 accent)
    {
        // The whole strip is a target. Inset the two endpoints so exact full speed is easy to click.
        float em = layout.Em, x = at.X + layout.BarWidth / 2;
        var size = new float2(layout.BarWidth, layout.BodyHeight);
        var bar = new SpeedBar(at.Y + .3f * em, at.Y + size.Y - .3f * em, top);
        BarTop = bar.Top - viewportPos.Y;
        BarBottom = bar.Bottom - viewportPos.Y;
        BarX = x - viewportPos.X;
        BarRange = top;
        ImGui.InvisibleButton("##ooo-rovers-core_rover_speed_bar"u8, size);
        bool hovered = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        var io = ImGui.GetIO();
        if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left)) Clicked = bar.SpeedAt(io.MousePos.Y);
        else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Clicked = 0;
        else if (hovered && io.MouseWheel != 0)
            Clicked = Math.Clamp(set + MathF.Sign(io.MouseWheel) * DriveKeys.SpeedStep, -top, top);
        if (hovered || active) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetItemTooltip("Click or drag to set speed. Scroll for 0.5 m/s steps. Right-click to stop."u8);

        float thumb = bar.RowOf(set), mark = bar.RowOf(motor);
        if (hovered || active) draw.AddRectFilled(at, at + size, new ImColor8(255, 255, 255, 24), 4);
        draw.AddRectFilled(new float2(x - .2f * em, bar.Top), new float2(x + .2f * em, bar.Bottom), Track, 3);
        for (int i = -2; i <= 2; i++)
        {
            float y = bar.Middle + i * bar.Half / 2;
            float half = (i == 0 ? .58f : .32f) * em;
            draw.AddLine(new float2(x - half, y), new float2(x + half, y), i == 0 ? Muted : Dim);
        }
        if (set != 0) draw.AddRectFilled(new float2(x - .2f * em, Math.Min(thumb, bar.Middle)),
            new float2(x + .2f * em, Math.Max(thumb, bar.Middle)), accent);
        draw.AddRectFilled(new float2(x - .46f * em, thumb - 2), new float2(x + .46f * em, thumb + 2), accent, 2);
        draw.AddTriangleFilled(new float2(x + .34f * em, mark), new float2(x + .72f * em, mark - .23f * em),
            new float2(x + .72f * em, mark + .23f * em), Ink);
    }

    private static void Readouts(ImDrawListPtr draw, float2 at, HudText.Layout layout, RoverInstance rover,
        HudText.Blocked why, float speed, float set, float rpm, ImColor8 accent, int assist)
    {
        float em = layout.Em;
        var font = ImGui.GetFont();
        var second = at + new float2(layout.SpeedColumn + layout.Gap, 0);
        var offset = new float2(0, layout.Small);
        draw.AddText(font, layout.Small, at, Muted, HudText.SpeedLabel);
        if (assist != 0) draw.AddText(font, layout.Small, second, accent, "CRAB"u8);
        else if (rover.Coasting) draw.AddText(font, layout.Small, second, Muted, "COAST"u8);
        else draw.AddText(font, layout.Small, second, accent, HudText.SetLabel);
        var text = new HudText(stackalloc byte[HudText.BufferSize]);
        draw.AddText(font, layout.Large, at + offset, Ink, text.Speed(speed));
        if (assist == 0 && rover.Coasting) draw.AddText(font, layout.Large, second + offset, Muted, "—"u8);
        else draw.AddText(font, layout.Large, second + offset, accent, text.Speed(set));
        ReadoutHelp(at, new float2(layout.SpeedColumn, 2.4f * em), "Actual forward speed in metres per second (negative is reverse)."u8);
        ReadoutHelp(second + offset, new float2(layout.SpeedColumn, 1.55f * em), rover.Coasting
            ? "Coasting: there is no set speed. Use the drive keys or speed bar to apply power."u8
            : "Set speed in metres per second. Use the drive keys or speed bar to adjust it; BRAKE stops."u8);
        second = at + new float2(layout.Column + layout.Gap, 0);
        offset.Y = 2.55f * em;
        if (why != HudText.Blocked.None)
        {
            draw.AddText(font, layout.Small, at + offset, Bad, HudText.Reason(why));
            ReadoutHelp(at + offset, new float2(layout.BodyWidth, 1.1f * em), why switch
            {
                HudText.Blocked.NoPower => "Recharge the rover's batteries before driving."u8,
                HudText.Blocked.NoSignal => "Restore communications or board a kitten to drive locally."u8,
                HudText.Blocked.NoDriver => "Provide a powered core or a kitten able to drive."u8,
                HudText.Blocked.SwitchedOff => "Click the lightning bolt or press T to switch the rover on."u8,
                _ => "The rover needs ground contact before the driving controls engage."u8,
            });
        }
        else
        {
            float steer = assist == 0 ? rover.Keys.Steer : 0, crab = assist == 0 ? rover.Keys.Crab : assist;
            DriveKey held = assist == 0 ? DriveKeys.MapSteer(KeyHooks.Held, rover.SteerKeys) : DriveKey.None;
            float spin = ((held & DriveKey.SpinRight) != 0 ? 1 : 0) - ((held & DriveKey.SpinLeft) != 0 ? 1 : 0);
            draw.AddText(font, layout.Small, at + offset, Muted, text.Rpm(rpm));
            SteeringArc(draw, second + offset, em, spin != 0 ? spin : steer != 0 ? steer : crab);
            float maxCurvature = rover.Solver?.Drive.Geometry.MaxCurvature ?? 0;
            draw.AddText(font, layout.Small, second + offset + new float2(1.6f * em, 0), Muted,
                text.Turn(spin != 0, steer * maxCurvature, crab));
        }
        draw.AddLine(at + new float2(0, 3.7f * em), at + new float2(layout.BodyWidth, 3.7f * em), Track);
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
        var centre = at + new float2(.63f * em, .75f * em);
        float r = .6f * em;
        draw.PathArcTo(centre, r, MathF.PI, 2 * MathF.PI, 16);
        draw.PathStroke(Dim, ImDrawFlags.None, 1.5f);
        float a = MathF.PI * 1.5f + Math.Clamp(steer, -1, 1) * MathF.PI * 0.5f;
        draw.AddLine(centre, centre + r * new float2(MathF.Cos(a), MathF.Sin(a)), Ink, 2);
    }

    // Slip lamp: lit above 0.3 and off again below 0.2, only while a wheel turns or the rover moves (at rest the slip ratio means nothing).
    private const float SlipOn = 0.3f, SlipOff = 0.2f, SlipMinSpeed = 0.1f;
    private static bool _slipLit;

    // Readouts are window background, so they can explain themselves without taking away the drag gesture.
    internal static bool ReadoutHovered(float2 at, float2 size) => ImGui.IsWindowHovered()
        && ImGui.IsMouseHoveringRect(at, at + size);

    internal static void ReadoutHelp(float2 at, float2 size, ImString help)
    {
        if (ImGui.IsAnyItemActive() || !ReadoutHovered(at, size)) return;
        ShowReadoutHelp(help);
    }

    internal static void ShowReadoutHelp(ImString help)
    {
        // Near a screen edge a floating tooltip can open outside the game's viewport.
        var view = ImGui.GetMainViewport();
        var tip = ImGui.CalcTextSize(help) + ImGui.GetStyle().WindowPadding * 2;
        var mouse = ImGui.GetMousePos();
        float gap = ImGui.GetFontSize();
        var last = view.WorkPos + view.WorkSize - tip;
        if (mouse.X + gap > last.X || mouse.Y + gap > last.Y)
        {
            float x = mouse.X + gap > last.X ? mouse.X - gap - tip.X : mouse.X + gap;
            float y = mouse.Y + gap > last.Y ? mouse.Y - gap - tip.Y : mouse.Y + gap;
            ImGui.SetNextWindowViewport(view.ID);
            ImGui.SetNextWindowPos(new float2(MathF.Max(view.WorkPos.X, x), MathF.Max(view.WorkPos.Y, y)));
        }
        if (ImGui.BeginTooltip())
        {
            ImGui.Text(help);
            ImGui.EndTooltip();
        }
    }

    private static bool ActionButton(ImDrawListPtr draw, float2 viewportPos, HudText.Layout layout, float width, bool lit,
        ImString id, ImString label, ImString tooltip, out float2 centre) =>
        ActionButton(draw, viewportPos, new float2(width, layout.ButtonHeight), layout.Small, lit, id, label, tooltip, out centre);

    internal static bool ActionButton(ImDrawListPtr draw, float2 viewportPos, float2 size, float fontSize, bool lit,
        ImString id, ImString label, ImString tooltip, out float2 centre)
    {
        var at = ImGui.GetCursorScreenPos();
        centre = at + size * 0.5f - viewportPos;
        bool clicked = ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!tooltip.IsEmpty) ImGui.SetItemTooltip(tooltip);
        var fill = lit ? ActiveFill : ButtonFill;
        draw.AddRectFilled(at, at + size, hovered ? Track : fill, 4);
        if (hovered) draw.AddRect(at, at + size, Muted, 4);
        if (label.IsEmpty) return clicked; // The camera and steering buttons draw their own icons.
        var font = ImGui.GetFont();
        var textSize = font.CalcTextSizeA(fontSize, float.MaxValue, 0, label);
        draw.AddText(font, fontSize, at + (size - textSize) * .5f, lit ? Lit : Ink, label);
        return clicked;
    }

    private static void DrawAidButtons(ImDrawListPtr draw, float2 viewportPos, float2 body, HudText.Layout layout,
        RoverInstance rover, HudText.Blocked why, RoverSnapshot? snap, int assist)
    {
        // Shift bypasses traction for ordinary Sticky and Car control, and never writes the saved preference.
        bool shift = assist == 0 && (KeyHooks.Held & DriveKey.Fast) != 0;
        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        bool fresh = why == HudText.Blocked.None && snap is { Solved: true } && rover.NearGround
            && !rover.OnRails && Universe.SimulationSpeed > 0 && now >= rover.WakeInputUntil
            && now - rover.SeenStepReal < RoverControl.StepRecent;
        AidPadding = layout.AidPadding;
        AidDotRadius = layout.AidDotRadius;
        var at = body + new float2(layout.AidOffset, 0);
        var size = new float2(layout.AidWidth, layout.AidButtonHeight);
        var font = ImGui.GetFont();
        DriveAids clickedAids = DriveAids.None;
        for (int i = 0; i < AidButtons.Length; i++)
        {
            DriveAids flag = (DriveAids)(1 << i);
            ImString label = i == 0 ? "TRAC"u8 : i == 1 ? "STEER"u8 : "HOLD"u8;
            ImString description = i == 0 ? "Traction limit reduces wheel torque and speed to keep grip. Hold Left Shift to bypass temporarily."u8
                : i == 1 ? "Steering limit reduces turns at speed to help keep the rover upright."u8
                : "Downhill hold engages the brakes at low speed when no drive or steering input is requested."u8;
            var min = at + new float2(0, i * (layout.AidButtonHeight + layout.AidGap));
            var max = min + size;
            ImGui.SetCursorScreenPos(min);
            ImGui.PushID(i);
            bool clicked = ImGui.InvisibleButton("##driver_aid"u8, size);
            ImGui.PopID();
            if (clicked)
            {
                int count = flag == DriveAids.DownhillHold ? 2 : AidSettings.MaxLevel + 1;
                rover.Assists = rover.Assists.WithLevel(flag, (rover.Assists.Level(flag) + 1) % count);
                clickedAids |= flag;
            }
            var effective = HudText.EffectiveAids(rover.Aids, shift);
            var active = HudText.VisibleAids(effective, snap?.ActiveAids ?? DriveAids.None, fresh, rover.Coasting) & ~clickedAids;
            bool saved = (rover.Aids & flag) != 0, enabled = (effective & flag) != 0, intervening = (active & flag) != 0;
            bool hovered = ImGui.IsItemHovered();
            if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImString state = !saved ? "Disabled"u8 : !enabled ? "Enabled · Shift bypass"u8 : intervening ? "Enabled · Intervening"u8 : "Enabled · Idle"u8;
            int level = rover.Assists.Level(flag);
            bool graded = flag != DriveAids.DownhillHold;
            if (graded) ImGui.SetItemTooltip($"{description}\n{state}. Level {level}/3. Click to cycle Off, 1, 2, 3.");
            else ImGui.SetItemTooltip($"{description}\n{state}. Click to toggle.");
            ImColor8 fill = enabled ? (hovered ? Track : default) : (hovered ? AidDisabledHover : AidDisabledFill);
            var dot = intervening ? Lit : AidIdleDot;
            if (!enabled || hovered) draw.AddRectFilled(min, max, fill, .22f * layout.Em);
            if (hovered) draw.AddRect(min, max, Muted, .22f * layout.Em);
            var dotAt = min + new float2(layout.AidPadding + layout.AidDotRadius, size.Y * .5f);
            draw.AddCircleFilled(dotAt, layout.AidDotRadius, dot, 16);
            var textSize = font.CalcTextSizeA(layout.Small, float.MaxValue, 0, label);
            float right = max.X - layout.AidLabelPadding;
            float left = right - textSize.X;
            draw.AddText(font, layout.Small, new float2(left, min.Y + (size.Y - textSize.Y) * .5f), Ink, label);
            // Bars show the saved strength even while Shift temporarily bypasses traction.
            if (graded)
            {
                for (int bar = 0; bar < AidSettings.MaxLevel; bar++)
                {
                    float x = MathF.Round(right + .55f * layout.AidPadding + bar * layout.AidBarStride);
                    float half = .30f * layout.Em;
                    draw.AddRectFilled(new float2(x, dotAt.Y - half),
                        new float2(x + MathF.Max(1, MathF.Round(layout.AidBarWidth)), dotAt.Y + half),
                        bar < level ? AidBarOn : AidBarOff, .06f * layout.Em);
                }
            }
            AidButtons[i] = new AidVisual(min - viewportPos, max - viewportPos, dotAt - viewportPos, left - viewportPos.X, right - viewportPos.X,
                fill.AsUint(), dot.AsUint(), level);
        }
        ResetVisible = rover.Recovery.CanReset(rover);
        if (ResetVisible)
        {
            ImGui.SetCursorScreenPos(at + new float2(0, 3 * (layout.AidButtonHeight + layout.AidGap)));
            if (ActionButton(draw, viewportPos, size, layout.Small, false, "##ooo-rovers-core_rover_reset"u8,
                    "RESET"u8, "Choose where to drop the rover back onto its wheels"u8, out ResetCentre))
                RoverResetPopup.Open(rover.Vehicle);
        }
        AidEffective = HudText.EffectiveAids(rover.Aids, shift);
        AidActive = HudText.VisibleAids(AidEffective, snap?.ActiveAids ?? DriveAids.None, fresh, rover.Coasting) & ~clickedAids;
    }

    private static bool SpinButton(ImDrawListPtr draw, float2 viewportPos, float side, RoverInstance rover,
        HudText.Blocked why, int direction, ImString id, out float2 centre)
    {
        var at = ImGui.GetCursorScreenPos();
        var size = new float2(side);
        var mid = at + size * .5f;
        centre = mid - viewportPos;
        bool enabled = KeyHooks.CanHudSpin(rover);
        ImGui.BeginDisabled(!enabled);
        ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
        bool held = enabled && ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        var key = direction < 0 ? DriveKey.SpinLeft : DriveKey.SpinRight;
        bool lit = held && KeyHooks.HoldHudSpin(rover, key, ImGui.IsItemActivated());
        ImGui.EndDisabled();
        if (hovered && enabled) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!held && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled | ImGuiHoveredFlags.ForTooltip) && ImGui.BeginTooltip())
        {
            ImGui.Text(direction < 0 ? "Spin left"u8 : "Spin right"u8);
            if (enabled) ImGui.Text(direction < 0 ? "Hold to use the spin-left key (J by default)."u8 : "Hold to use the spin-right key (L by default)."u8);
            else if (why != HudText.Blocked.None) ImGui.Text(HudText.Reason(why));
            else ImGui.Text(Universe.SimulationSpeed <= 0 ? "Resume time to drive the rover."u8 : "Rover driving input is unavailable."u8);
            ImGui.EndTooltip();
        }
        draw.AddRectFilled(at, at + size, lit ? ActiveFill : enabled && hovered ? Track : ButtonFill, 4);
        if (hovered && enabled) draw.AddRect(at, at + size, lit ? Lit : Muted, 4);
        ImColor8 ink = lit ? Lit : enabled ? Ink : Dim;
        float radius = .30f * side, stroke = MathF.Max(1, .068f * side);
        Span<float2> arc = stackalloc float2[20];
        float end = .75f * MathF.PI, start = -.75f * MathF.PI;
        for (int i = 0; i < arc.Length; i++)
        {
            float a = start + (end - start) * i / (arc.Length - 1);
            arc[i] = mid + radius * new float2(direction * MathF.Cos(a), MathF.Sin(a));
        }
        draw.AddPolyline(arc, ink, ImDrawFlags.None, stroke);
        var tangent = new float2(-direction * MathF.Sin(end), MathF.Cos(end));
        var normal = new float2(-tangent.Y, tangent.X);
        float2 tip = arc[^1], back = tip - .17f * side * tangent;
        draw.AddLine(back + .11f * side * normal, tip, ink, stroke);
        draw.AddLine(back - .11f * side * normal, tip, ink, stroke);
        return lit;
    }

    private static void CrabButton(ImDrawListPtr draw, float2 viewportPos, float side, RoverInstance rover,
        HudText.Blocked why, int direction, ImString id, out float2 centre)
    {
        var at = ImGui.GetCursorScreenPos();
        var size = new float2(side);
        var mid = at + size * .5f;
        centre = mid - viewportPos;
        int crab = CrabAssist.Direction(rover);
        bool enabled = crab == direction || (crab == 0 && CrabAssist.Ready(rover));
        ImGui.BeginDisabled(!enabled);
        ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);
        bool held = enabled && ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left);
        if (held) CrabAssist.Hold(rover, direction, hovered && ImGui.IsItemActivated());
        ImGui.EndDisabled();
        bool lit = held && CrabAssist.Direction(rover) == direction;
        if (hovered && enabled) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (!held && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled | ImGuiHoveredFlags.ForTooltip))
        {
            if (ImGui.BeginTooltip())
            {
                ImGui.Text(direction < 0 ? "Crab left"u8 : "Crab right"u8);
                ImGui.Text(enabled ? "Hold to creep diagonally forward."u8 : CrabBlocked(why, crab));
                ImGui.EndTooltip();
            }
        }
        draw.AddRectFilled(at, at + size, lit ? new ImColor8(255, 196, 65, 70)
            : enabled && hovered ? Track : ButtonFill, 4);
        if (enabled && hovered) draw.AddRect(at, at + size, lit ? Lit : Muted, 4);
        var ink = lit ? Lit : enabled ? Ink : Dim;
        float scale = .70f * side, stroke = MathF.Max(1, .068f * side);
        float2 P(float x, float y) => mid + new float2(direction * x, y) * scale;
        draw.AddBezierCubic(P(.38f, -.40f), P(-.48f, -.68f), P(-.63f, .26f), P(-.23f, .42f), ink, stroke);
        draw.AddBezierCubic(P(-.23f, .42f), P(.12f, .58f), P(.46f, .23f), P(.43f, -.08f), ink, stroke);
        draw.AddBezierCubic(P(.43f, -.08f), P(.30f, .08f), P(.13f, .17f), P(-.06f, .18f), ink, stroke);
        draw.AddBezierCubic(P(-.06f, .18f), P(-.04f, -.05f), P(.12f, -.30f), P(.38f, -.40f), ink, stroke);
    }

    private static ImString CrabBlocked(HudText.Blocked why, int crab)
    {
        if (crab != 0) return "Release the other crab control first."u8;
        if (why != HudText.Blocked.None) return HudText.Reason(why);
        return CrabAssist.Why switch
        {
            CrabAssist.Blocked.Ground => "All wheels need to touch the ground. Let the rover settle."u8,
            CrabAssist.Blocked.Chassis => "The chassis is touching terrain. Free or reset the rover."u8,
            CrabAssist.Blocked.Speed => "Raise the maximum drive speed in Rover settings."u8,
            CrabAssist.Blocked.Steering => "Every wheel must be steerable with steering enabled in TELEM Settings."u8,
            CrabAssist.Blocked.Locked => "Unlock all wheels in TELEM Settings."u8,
            CrabAssist.Blocked.Drive => "Enable Drive and positive torque on at least one powered wheel in TELEM Settings."u8,
            CrabAssist.Blocked.Moving => "Brake and wait for the rover and its wheels to stop."u8,
            CrabAssist.Blocked.Command => "Set speed to zero and release the driving keys."u8,
            _ => Universe.SimulationSpeed <= 0 ? "Resume time to use the crab control."u8
                : "Rover driving input is unavailable."u8,
        };
    }

    // Keep this area free of widgets so the window background receives the drag.
    internal static void DrawGrip(ImDrawListPtr draw, float2 at, float em)
    {
        for (int i = 0; i < 6; i++)
            draw.AddCircleFilled(at + new float2(-(i % 2) * .23f, .13f + i / 2 * .22f) * em, .06f * em, Dim);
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
        float gap = layout.StatusGap;
        var textOffset = new float2(0, (layout.Small - layout.StatusFont) * .5f);
        var font = ImGui.GetFont();
        var charge = power is { Out: true } ? Bad : power != null && power.Charge < .1f ? Lit : Muted;
        var text = new HudText(stackalloc byte[HudText.BufferSize]);
        draw.AddText(font, layout.StatusFont, at + textOffset, charge, text.Power(power?.Charge ?? float.NaN));
        ReadoutHelp(at, new float2(layout.LampWidths.Power, layout.Em),
            "Battery charge. The lightning bolt switches rover power on or off."u8);
        at.X += layout.LampWidths.Power + gap;
        draw.AddText(font, layout.StatusFont, at + textOffset, _slipLit ? Lit : Dim, "SLIP"u8);
        ReadoutHelp(at, new float2(layout.LampWidths.Slip, layout.Em),
            "Wheel slip. Gold means a moving wheel is slipping on the ground. Ease the throttle for grip."u8);
        at.X += layout.LampWidths.Slip + gap;
        draw.AddText(font, layout.StatusFont, at + textOffset, touching < wheels ? Lit : Dim, text.Air(wheels - touching));
        ReadoutHelp(at, new float2(layout.LampWidths.Air, layout.Em),
            "Number of wheels off the ground. Gold means some or all wheels have lost contact."u8);
        at.X += layout.LampWidths.Air + gap;
        var clock = limiting ? Lit : Dim;
        var centre = at + new float2(.4f * layout.Em, layout.Small * .5f);
        draw.AddCircle(centre, .32f * layout.Em, clock, 16, 1.5f);
        draw.AddLine(centre, centre - new float2(0, .2f * layout.Em), clock);
        draw.AddLine(centre, centre + new float2(.15f * layout.Em, .08f * layout.Em), clock);
        if (limiting) draw.AddText(font, layout.StatusFont, at + new float2(layout.Em, textOffset.Y), Lit, text.Clock(pace));
        ReadoutHelp(at, new float2(layout.LampWidths.Clock, layout.Em),
            "Gold means rover simulation is temporarily limiting time compression. The number is the effective speed limit."u8);
    }

    private static void PowerButton(ImDrawListPtr draw, float2 at, float2 viewportPos, float side, RoverInstance rover)
    {
        var size = new float2(side);
        ImGui.SetCursorScreenPos(at);
        bool available = rover.Layout.Core >= 0 && RoverSystem.Service != null;
        if (!available) ImGui.BeginDisabled();
        bool clicked = ImGui.InvisibleButton("##rover-power-toggle"u8, size);
        bool hovered = ImGui.IsItemHovered();
        if (!available) ImGui.EndDisabled();
        if (clicked && available)
            RoverSystem.Service?.TrySetPower(rover.Vehicle.Id, rover.PowerOn ? RoverPower.Off : RoverPower.On);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            ImGui.SetTooltip(rover.PowerOn ? "Switch rover power off (T)"u8 : "Switch rover power on (T)"u8);
        }
        PowerCentre = at + size * .5f - viewportPos;
        var fill = rover.PowerOn ? ActiveFill : AidDisabledFill;
        var ink = rover.PowerOn ? Lit : Bad;
        if (hovered && available) fill = rover.PowerOn ? new ImColor8(255, 196, 65, 70) : AidDisabledHover;
        draw.AddRectFilled(at, at + size, fill, .22f * side);
        if (hovered && available) draw.AddRect(at, at + size, ink, .22f * side);
        if (!available) ink = Dim;
        float2 mid = at + size * .5f;
        float2 P(float x, float y) => mid + new float2(x, y) * side;
        float stroke = MathF.Max(1, .065f * side);
        draw.AddLine(P(.05f, -.35f), P(-.25f, .04f), ink, stroke);
        draw.AddLine(P(-.25f, .04f), P(-.03f, .04f), ink, stroke);
        draw.AddLine(P(-.03f, .04f), P(-.09f, .35f), ink, stroke);
        draw.AddLine(P(-.09f, .35f), P(.25f, -.07f), ink, stroke);
        draw.AddLine(P(.25f, -.07f), P(.03f, -.07f), ink, stroke);
        draw.AddLine(P(.03f, -.07f), P(.05f, -.35f), ink, stroke);
    }

    private static void SettingsButton(ImDrawListPtr draw, float2 at, float2 viewportPos, float side)
    {
        ImGui.SetCursorScreenPos(at);
        if (ActionButton(draw, viewportPos, new float2(side), 0, RoverWindow.Visible,
                "##ooo-rovers-core_settings"u8, ImString.Empty, "Toggle rover settings"u8, out SettingsCentre))
            RoverSystem.ToggleWindow();

        var centre = at + new float2(.5f * side);
        var ink = RoverWindow.Visible ? Lit : Muted;
        // Keep the bore clear against the normal, hovered and active button backgrounds.
        draw.AddCircle(centre, .21f * side, ink, 24, .15f * side);
        for (int i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * (MathF.PI / 4));
            var axis = new float2(cos, sin) * side;
            draw.AddLine(centre + axis * .24f, centre + axis * .36f, ink, .14f * side);
        }
    }

    private static void ClutterButton(ImDrawListPtr draw, float2 at, float2 viewportPos, float side)
    {
        // The native terrain-debug checkbox owns this flag, so either control can change it.
        bool enabled = ClutterEcotypePhysicalData.DebugDrawColliders;
        ImGui.SetCursorScreenPos(at);
        if (ActionButton(draw, viewportPos, new float2(side), 0, enabled,
                "##ooo-rovers-core_clutter_colliders"u8, ImString.Empty, "Toggle drawing clutter colliders"u8, out ClutterCentre))
            ClutterEcotypePhysicalData.DebugDrawColliders = enabled = !enabled;

        var middle = at + new float2(side * .5f);
        var width = new float2(.42f, .12f) * side;
        var depth = new float2(-.25f, .19f) * side;
        var height = new float2(0, -.43f) * side;
        float2 Vertex(float x, float y, float z) => middle + width * x + depth * y + height * z;
        var color = enabled ? Lit : Muted;
        float stroke = MathF.Max(1, .055f * side);
        for (float a = -.5f; a <= .5f; a += 1)
        for (float b = -.5f; b <= .5f; b += 1)
        {
            draw.AddLine(Vertex(-.5f, a, b), Vertex(.5f, a, b), color, stroke);
            draw.AddLine(Vertex(a, -.5f, b), Vertex(a, .5f, b), color, stroke);
            draw.AddLine(Vertex(a, b, -.5f), Vertex(a, b, .5f), color, stroke);
        }
    }
}
