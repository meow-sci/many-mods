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
    internal static bool TorqueLinked { get; private set; } = true;
    private const float LimitsHeaderY = -.25f;
    internal static float2[] ModeCentres { get; private set; } = [];
    internal static float2[] SteeringCentres { get; private set; } = [];
    internal static float2[] TorqueTops { get; private set; } = [];
    internal static float2[] TorqueBottoms { get; private set; } = [];
    internal static readonly float2[] ModeChoices = new float2[3];

    private const int MaxColumns = 4;
    private const float RowHeight = 4.65f;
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
        }
        Array.Fill(ModeChoices, new float2(float.NaN));
        DrawTorqueLock(draw, at + new float2(0, LimitsHeaderY * em), em, viewport);
        Text(draw, at + new float2(1.45f, LimitsHeaderY + .2f) * em, .67f * em, Muted, "MAX TORQUE  N·m"u8);
        float? linkedPercent = null;
        bool limited = false;
        int rows = Math.Max(1, LimitsRows(count));
        int columns = (count + rows - 1) / rows;
        for (int slot = 0; slot < count; slot++)
        {
            int i = _order[slot];
            var pos = SettingsAt(at, slot, count, em);
            if (slot % columns != 0)
                draw.AddLine(pos + new float2(-.1f, .2f) * em, pos + new float2(-.1f, 2.86f) * em, Track);
            // A rebuild or vehicle switch must not hand an open popup or an active drag to a different wheel.
            ImGui.PushID(HashCode.Combine(rig, i));
            try
            {
                var original = rover.GetWheelControl(i);
                var setting = original;
                ref readonly var wheel = ref rig.Wheels[i];
                var motor = rover.GetEffectiveMotor(i);
                float width = SettingsWidth(em);
                if (HoveredWheel == i)
                    draw.AddRect(pos - new float2(.05f * em), pos + new float2(width + .05f * em, 4.31f * em),
                        Ink, .2f * em, ImDrawFlags.None, MathF.Max(1, .07f * em));
                var wheelInk = IsAirborne(snap, i) ? Airborne : Muted;
                if (motor != null)
                {
                    float percent = TorqueSlider(draw, pos, em, viewport, width, i, setting.TorquePercent, out bool adjusted);
                    if (TorqueLinked && adjusted) linkedPercent = percent;
                    bool capped = percent < 100;
                    limited |= capped;
                    var label = pos + new float2(width * .67f, .17f * em);
                    Center(draw, label, .67f * em, wheelInk, $"W{i + 1}");
                    if (capped) draw.AddCircleFilled(label + new float2(-.82f, .34f) * em, .12f * em, Lit);
                    Center(draw, label + new float2(0, .78f * em), .89f * em, capped ? Lit : Ink, $"{percent:0}%");
                    Center(draw, label + new float2(0, 1.81f * em), .69f * em, Muted, $"{motor.StallTorque * percent / 100:0.#}");
                    if (!TorqueLinked && percent != setting.TorquePercent) setting = setting with { TorquePercent = percent };
                }
                else
                {
                    TorqueTops[i] = TorqueBottoms[i] = new float2(float.NaN);
                    Center(draw, pos + new float2(width * .5f, .17f * em), .67f * em, wheelInk, $"W{i + 1}");
                    Center(draw, pos + new float2(width * .5f, 1.3f * em), .65f * em, Dim, "NO MOTOR"u8);
                }

                var buttons = pos + new float2(0, 3.03f * em);
                float side = 1.23f * em, modeOffset = side + .16f * em;
                ImGui.SetCursorScreenPos(buttons);
                if (SteeringButton(draw, viewport, side, i, Steering.Steers(wheel), setting.Steering, out SteeringCentres[i]))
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
        if (linkedPercent is { } cap && rover.Vehicle.IsControllable)
        {
            for (int i = 0; i < count; i++)
            {
                if (rover.GetEffectiveMotor(i) == null) continue;
                var setting = rover.GetWheelControl(i);
                if (setting.TorquePercent != cap) rover.SetWheelControl(i, setting with { TorquePercent = cap });
            }
            limited = cap < 100;
        }
        Lamp(draw, at + new float2(17.2f, LimitsHeaderY + .2f) * em, em, limited, "TORQUE CAP"u8);
        var rule = at + new float2(0, expansion - .53f * em);
        draw.AddLine(rule, rule + new float2(22.9f * em, 0), Track);
    }

    private static void DrawTorqueLock(ImDrawListPtr draw, float2 at, float em, float2 viewport)
    {
        float side = 1.08f * em;
        ImGui.SetCursorScreenPos(at);
        if (ActionButton(draw, viewport, new float2(side), em, TorqueLinked, "##torque-link"u8, ""u8,
                "Link all motor torque limits. Unlock to adjust each wheel separately."u8, out TorqueLockCentre))
            TorqueLinked = !TorqueLinked;
        var mid = TorqueLockCentre + viewport;
        var ink = TorqueLinked ? Lit : Ink;
        float stroke = MathF.Max(1, .07f * side);
        var min = mid + new float2(-.25f, -.02f) * side;
        var max = mid + new float2(.25f, .30f) * side;
        draw.AddRect(min, max, ink, .045f * side, ImDrawFlags.None, stroke);
        var left = mid + new float2(-.15f, -.02f) * side;
        var right = mid + new float2(.15f, TorqueLinked ? -.02f : -.13f) * side;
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

    private static float TorqueSlider(ImDrawListPtr draw, float2 at, float em, float2 viewport, float width, int i, float percent, out bool adjusted)
    {
        var size = new float2(1.35f, 2.91f) * em;
        // Leave room past both ends, and align the extreme positions to reachable pointer pixels.
        float x = at.X + .17f * width;
        at.X = x - size.X * .5f;
        float top = MathF.Round(at.Y + .2f * em), bottom = MathF.Round(at.Y + size.Y - .2f * em);
        TorqueTops[i] = new float2(x, top) - viewport;
        TorqueBottoms[i] = new float2(x, bottom) - viewport;
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton("##torque"u8, size);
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
        ImGui.SetItemTooltip($"{WheelName(i)}\nMaximum motor torque in Drive. Drag or scroll to adjust. Right-click for full torque.");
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
