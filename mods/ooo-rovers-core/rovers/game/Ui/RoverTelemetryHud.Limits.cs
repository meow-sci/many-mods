using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;
using static MeowSci.OutOfOptions.Rovers.RoverHud;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class RoverTelemetryHud
{
    internal static bool LimitsVisible { get; private set; }

    // Hit targets relative to the main viewport for pointer tests. Wheel indices match the rig, not display order.
    internal static float2 LimitsCentre;
    internal static float2 TorqueCapCentre, TorqueLockCentre;
    internal static bool LimitsLinked { get; private set; } = true;
    private const float LimitsHeaderY = -.25f;
    internal static float2[] ModeCentres { get; private set; } = [];
    internal static float2[] SteeringCentres { get; private set; } = [];
    internal static float2[] TorqueTops { get; private set; } = [];
    internal static float2[] TorqueBottoms { get; private set; } = [];
    internal static float2[] SteeringRateTops { get; private set; } = [];
    internal static float2[] SteeringRateBottoms { get; private set; } = [];
    internal static readonly float2[] ModeChoices = new float2[3];

    private const int MaxColumns = 4;
    private const float SettingsTileHeight = 6.71f;
    private const float RowHeight = SettingsTileHeight + .39f;
    private const float Pitch = 23.1f / MaxColumns;
    private static int LimitsRows(int wheels) => (wheels + MaxColumns - 1) / MaxColumns;
    private static float LimitsHeight(int wheels) => 1.48f + RowHeight * LimitsRows(wheels);
    private static float SettingsWidth(float em) => (Pitch - .2f) * em;

    private static float2 SettingsAt(float2 at, int slot, int count, float em)
    {
        int rows = Math.Max(1, LimitsRows(count));
        int columns = (count + rows - 1) / rows, row = slot / columns;
        float inset = (MaxColumns - Math.Min(columns, count - row * columns)) * .5f;
        return at + new float2((slot % columns + inset) * Pitch, 1.13f + row * RowHeight) * em;
    }

    private static void DrawLimits(ImDrawListPtr draw, float2 at, float em, float expansion, float2 viewport,
        RoverInstance rover, RoverRig rig, RoverSnapshot? snap)
    {
        int count = rig.WheelCount;
        if (ModeCentres.Length != count)
        {
            ModeCentres = new float2[count];
            SteeringCentres = new float2[count];
            TorqueTops = new float2[count];
            TorqueBottoms = new float2[count];
            SteeringRateTops = new float2[count];
            SteeringRateBottoms = new float2[count];
        }
        Array.Fill(ModeChoices, new float2(float.NaN));
        DrawLimitsLock(draw, at + new float2(0, LimitsHeaderY * em), em, viewport);
        Text(draw, at + new float2(1.45f, LimitsHeaderY + .2f) * em, .67f * em, Muted, "WHEEL LIMITS"u8);
        float? linkedTorque = null, linkedSteeringRate = null;
        bool limited = false;
        int rows = Math.Max(1, LimitsRows(count));
        int columns = (count + rows - 1) / rows;
        for (int slot = 0; slot < count; slot++)
        {
            int i = _order[slot];
            var pos = SettingsAt(at, slot, count, em);
            if (slot % columns != 0)
                draw.AddLine(pos + new float2(-.1f, .2f) * em, pos + new float2(-.1f, 5.22f) * em, Track);
            // A rebuild or vehicle switch must not hand an open popup or an active drag to a different wheel.
            ImGui.PushID(HashCode.Combine(rig, i));
            try
            {
                var original = rover.GetWheelControl(i);
                var setting = original;
                ref readonly var wheel = ref rig.Wheels[i];
                var motor = rover.GetEffectiveMotor(i);
                bool steerable = Steering.Steers(wheel);
                float width = SettingsWidth(em);
                if (HoveredWheel == i)
                    draw.AddRect(pos - new float2(.05f * em), pos + new float2(width + .05f * em, (SettingsTileHeight + .05f) * em),
                        Ink, .2f * em, ImDrawFlags.None, MathF.Max(1, .07f * em));
                var wheelInk = IsAirborne(snap, i) ? Airborne : Muted;
                Center(draw, pos + new float2(width * .5f, .05f * em), .67f * em, wheelInk, $"W{i + 1}");
                var torqueAt = pos + new float2(width * .25f, 0);
                var steerAt = pos + new float2(width * .75f, 0);
                Center(draw, torqueAt + new float2(0, .82f * em), .67f * em, motor == null ? Dim : Muted, "TRQ"u8);
                Center(draw, steerAt + new float2(0, .82f * em), .67f * em, steerable ? Muted : Dim, "STR"u8);
                if (motor != null)
                {
                    float percent = LimitSlider(draw, torqueAt + new float2(0, 1.53f * em), em, viewport,
                        "##torque"u8, $"{WheelName(i)}\nMaximum motor torque in Drive. Drag or scroll to adjust. Right-click for full torque.",
                        setting.TorquePercent, out TorqueTops[i], out TorqueBottoms[i], out bool adjusted);
                    if (LimitsLinked && adjusted) linkedTorque = percent;
                    bool capped = percent < 100;
                    limited |= capped;
                    Center(draw, torqueAt + new float2(0, 4.03f * em), .81f * em, capped ? Lit : Ink, $"{percent:0}%");
                    Center(draw, pos + new float2(width * .5f, 4.87f * em), .67f * em, Muted, $"{motor.StallTorque * percent / 100:0.#} N·m");
                    if (!LimitsLinked && percent != setting.TorquePercent) setting = setting with { TorquePercent = percent };
                }
                else
                {
                    TorqueTops[i] = TorqueBottoms[i] = new float2(float.NaN);
                    Center(draw, torqueAt + new float2(0, 2.48f * em), .59f * em, Dim, "NO"u8);
                    Center(draw, torqueAt + new float2(0, 3.13f * em), .59f * em, Dim, "MOTOR"u8);
                }

                if (steerable)
                {
                    float percent = LimitSlider(draw, steerAt + new float2(0, 1.53f * em), em, viewport,
                        "##steer-rate"u8, $"{WheelName(i)}\nSteering rate as a percentage of actuator speed, even with STEER assist off.\nHalf rate takes twice as long; zero holds the current angle.\nDrag or scroll to adjust. Right-click for full rate.",
                        setting.SteeringRatePercent, out SteeringRateTops[i], out SteeringRateBottoms[i], out bool adjusted);
                    if (LimitsLinked && adjusted) linkedSteeringRate = percent;
                    Center(draw, steerAt + new float2(0, 4.03f * em), .81f * em, percent < 100 ? Lit : Ink, $"{percent:0}%");
                    if (!LimitsLinked && percent != setting.SteeringRatePercent) setting = setting with { SteeringRatePercent = percent };
                }
                else
                {
                    SteeringRateTops[i] = SteeringRateBottoms[i] = new float2(float.NaN);
                    Center(draw, steerAt + new float2(0, 2.81f * em), .65f * em, Dim, "FIXED"u8);
                }

                var buttons = pos + new float2(0, 5.48f * em);
                float side = 1.23f * em, modeOffset = side + .16f * em;
                ImGui.SetCursorScreenPos(buttons);
                if (SteeringButton(draw, viewport, side, i, steerable, setting.Steering, out SteeringCentres[i]))
                    setting = setting with { Steering = !setting.Steering };
                ImGui.SetCursorScreenPos(buttons + new float2(modeOffset, 0));
                if (ActionButton(draw, viewport, new float2(width - modeOffset, side), .71f * em, setting.Mode == WheelMode.Locked,
                        "##mode"u8, Label(setting.Mode), $"{WheelName(i)}\nChoose the wheel mode", out ModeCentres[i]))
                    ImGui.OpenPopup("##modes"u8);
                if (ImGui.IsPopupOpen("##modes"u8))
                    setting = setting with { Mode = PickMode(setting.Mode, motor != null, viewport, em) };
                if (setting != original && rover.Vehicle.IsControllable) rover.SetWheelControl(i, setting);
            }
            finally { ImGui.PopID(); }
        }
        if ((linkedTorque.HasValue || linkedSteeringRate.HasValue) && rover.Vehicle.IsControllable)
        {
            for (int i = 0; i < count; i++)
            {
                var original = rover.GetWheelControl(i);
                var setting = original;
                if (linkedTorque is { } cap && rover.GetEffectiveMotor(i) != null)
                    setting = setting with { TorquePercent = cap };
                if (linkedSteeringRate is { } rate && Steering.Steers(rig.Wheels[i]))
                    setting = setting with { SteeringRatePercent = rate };
                if (setting != original) rover.SetWheelControl(i, setting);
            }
            if (linkedTorque.HasValue) limited = linkedTorque.Value < 100;
        }
        Lamp(draw, at + new float2(17.2f, LimitsHeaderY + .2f) * em, em, limited, "TORQUE CAP"u8);
        var rule = at + new float2(0, expansion - .53f * em);
        draw.AddLine(rule, rule + new float2(22.9f * em, 0), Track);
    }

    private static void DrawLimitsLock(ImDrawListPtr draw, float2 at, float em, float2 viewport)
    {
        float side = 1.08f * em;
        ImGui.SetCursorScreenPos(at);
        if (ActionButton(draw, viewport, new float2(side), em, LimitsLinked, "##torque-link"u8, ""u8,
                "Link torque and steering-rate limits across wheels. Unlock to adjust each wheel separately."u8, out TorqueLockCentre))
            LimitsLinked = !LimitsLinked;
        var mid = TorqueLockCentre + viewport;
        var ink = LimitsLinked ? Lit : Ink;
        float stroke = MathF.Max(1, .07f * side);
        var min = mid + new float2(-.25f, -.02f) * side;
        var max = mid + new float2(.25f, .30f) * side;
        draw.AddRect(min, max, ink, .045f * side, ImDrawFlags.None, stroke);
        var left = mid + new float2(-.15f, -.02f) * side;
        var right = mid + new float2(.15f, LimitsLinked ? -.02f : -.13f) * side;
        draw.AddLine(left, left + new float2(0, -.18f * side), ink, stroke);
        draw.AddLine(left + new float2(0, -.18f * side), mid + new float2(-.08f, -.29f) * side, ink, stroke);
        draw.AddLine(mid + new float2(-.08f, -.29f) * side, mid + new float2(.08f, -.29f) * side, ink, stroke);
        draw.AddLine(mid + new float2(.08f, -.29f) * side, mid + new float2(.15f, -.20f) * side, ink, stroke);
        draw.AddLine(mid + new float2(.15f, -.20f) * side, right, ink, stroke);
    }

    private static bool SteeringButton(ImDrawListPtr draw, float2 viewport, float side, int i, bool steerable, bool steering,
        out float2 centre)
    {
        ImGui.BeginDisabled(!steerable);
        ImString tooltip = $"{WheelName(i)}\n{(steerable ? "Toggle this wheel's steering"u8 : "This wheel has fixed steering"u8)}";
        bool clicked = ActionButton(draw, viewport, new float2(side), side, steering,
            "##steering"u8, ""u8, tooltip, out centre);
        ImGui.EndDisabled();

        var mid = centre + viewport;
        var ink = !steerable ? Dim : steering ? Lit : Ink;
        float r = .31f * side, stroke = MathF.Max(1, .065f * side);
        draw.AddCircle(mid, r, ink, 24, stroke);
        draw.AddCircle(mid, .075f * side, ink, 12, stroke);
        draw.AddLine(mid - new float2(r, 0), mid - new float2(.10f * side, 0), ink, stroke);
        draw.AddLine(mid + new float2(.10f * side, 0), mid + new float2(r, 0), ink, stroke);
        draw.AddLine(mid + new float2(0, .10f * side), mid + new float2(0, r), ink, stroke);
        return clicked;
    }

    private static float LimitSlider(ImDrawListPtr draw, float2 at, float em, float2 viewport, ImString id, ImString tooltip,
        float percent, out float2 topPoint, out float2 bottomPoint, out bool adjusted)
    {
        var size = new float2(1.9f, 2.41f) * em;
        // Leave room past both ends, and align the extreme positions to reachable pointer pixels.
        float x = at.X;
        at.X = x - size.X * .5f;
        float top = MathF.Round(at.Y + .2f * em), bottom = MathF.Round(at.Y + size.Y - .2f * em);
        topPoint = new float2(x, top) - viewport;
        bottomPoint = new float2(x, bottom) - viewport;
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton(id, size);
        bool hovered = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        var io = ImGui.GetIO();
        adjusted = true;
        if (active && ImGui.IsMouseDown(ImGuiMouseButton.Left))
            percent = Math.Clamp(MathF.Round(100 * (bottom - io.MousePos.Y) / (bottom - top)), 0, 100);
        else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) percent = 100;
        else if (hovered && io.MouseWheel != 0) percent = Math.Clamp(percent + MathF.Sign(io.MouseWheel), 0, 100);
        else adjusted = false;
        if (hovered || active)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            draw.AddRectFilled(at, at + size, ButtonFill, 4);
        }
        ImGui.SetItemTooltip(tooltip);
        float y = bottom - percent * .01f * (bottom - top);
        ImColor8 color = percent < 100 ? Lit : Forward;
        draw.AddRectFilled(new float2(x - .15f * em, top), new float2(x + .15f * em, bottom), Track, 2);
        draw.AddRectFilled(new float2(x - .15f * em, y), new float2(x + .15f * em, bottom), color, 2);
        var half = new float2(.46f, .1f) * em;
        draw.AddRectFilled(new float2(x, y) - half, new float2(x, y) + half, color, 2);
        return percent;
    }

    private static ImString Label(WheelMode mode) => mode switch
    {
        WheelMode.Freespin => "Freespin"u8,
        WheelMode.Locked => "Locked"u8,
        _ => "Drive"u8
    };

    private static WheelMode PickMode(WheelMode current, bool powered, float2 viewport, float em)
    {
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new ImColor8(18, 21, 23, 246));
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Header, ButtonFill);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, Track);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.43f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .3f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(.35f * em));
        HudResize.PushFont(.9f * em);
        bool open = ImGui.BeginPopup("##modes"u8);
        try
        {
            if (open)
            {
                for (int index = 0; index < ModeChoices.Length; index++)
                {
                    var mode = (WheelMode)index;
                    bool disabled = mode == WheelMode.Drive && !powered;
                    if (ImGui.Selectable(Label(mode), current == mode, disabled ? ImGuiSelectableFlags.Disabled : 0))
                        current = mode;
                    ModeChoices[index] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport;
                }
            }
        }
        finally
        {
            if (open) ImGui.EndPopup();
            ImGui.PopFont();
            ImGui.PopStyleVar(3);
            ImGui.PopStyleColor(5);
        }
        return current;
    }
}
