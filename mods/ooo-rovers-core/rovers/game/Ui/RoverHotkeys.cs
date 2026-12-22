using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using static MeowSci.OutOfOptions.Rovers.RoverHud;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>The driving HUD's non-modal shortcut guide. Position it next to the gauge so the toggle stays reachable.</summary>
internal static class RoverHotkeys
{
    private static readonly ImColor8 GuidePanel = new(0, 0, 0, 224);

    internal static bool Open;
    internal static float2 CloseCentre { get; private set; } = new(float.NaN);
    internal static float2 SettingsCentre { get; private set; } = new(float.NaN);

    internal static void Draw(SteerKeys steering, float2 hudCorner, float2 hudSize, float em)
    {
        CloseCentre = new(float.NaN);
        SettingsCentre = new(float.NaN);
        if (!Open) return;

        var view = ImGui.GetMainViewport();
        float gap = .45f * em;
        float2 hud = hudCorner + view.Pos;
        float2 workEnd = view.WorkPos + view.WorkSize;
        // The game draws its menu bar inside the viewport rather than reserving it in WorkPos.
        float above = hud.Y - view.WorkPos.Y - 1.6f * em - gap;
        float below = workEnd.Y - hud.Y - hudSize.Y - gap;
        float preferredHeight = 22.5f * em;
        bool placeAbove = above >= preferredHeight || above >= below;
        float room = placeAbove ? above : below;
        var size = new float2(MathF.Min(32f * em, view.WorkSize.X), MathF.Min(preferredHeight, room));
        if (size.Y < 4f * em) return;
        float left = Math.Clamp(hud.X, view.WorkPos.X, workEnd.X - size.X);
        float top = placeAbove ? hud.Y - gap - size.Y : hud.Y + hudSize.Y + gap;
        ImGui.SetNextWindowPos(new float2(left, top), ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, GuidePanel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.65f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool visible = ImGui.Begin("##ooo-rovers-core_rover_hotkey_guide"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoDocking
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        try
        {
            if (!visible) return;
            var draw = ImGui.GetWindowDrawList();
            var at = ImGui.GetCursorScreenPos();
            float right = at.X + ImGui.GetContentRegionAvail().X;
            draw.AddText(ImGui.GetFont(), 1.05f * em, at + new float2(0, .12f * em), Ink, "Rover controls & status"u8);
            ImGui.SetCursorScreenPos(new float2(right - 9.55f * em, at.Y));
            if (ActionButton(draw, view.Pos, new float2(8f, 1.3f) * em, .83f * em, RoverWindow.Visible,
                    "##rover_settings"u8, "Rover settings"u8, "Open the Rover window for drive, motor and other settings"u8, out var settings))
                RoverWindow.Open(RoverWindow.Page.Drive);
            SettingsCentre = settings;
            ImGui.SetCursorScreenPos(new float2(right - 1.3f * em, at.Y));
            if (ActionButton(draw, view.Pos, new float2(1.3f * em), .9f * em, false, "##close_hotkeys"u8,
                    "×"u8, "Close rover hotkeys"u8, out var close))
                Open = false;
            CloseCentre = close;

            ImGui.SetCursorScreenPos(at + new float2(0, 1.65f * em));
            DrawTable(steering, em);
        }
        finally { ImGui.End(); }
    }

    private static void DrawTable(SteerKeys steering, float em)
    {
        HudResize.PushFont(.9f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(.42f, .27f) * em);
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, Track);
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, ButtonFill);
        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.NoPadOuterX
            | ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.ScrollY;
        bool table = ImGui.BeginTable("##rover_hotkey_table"u8, 2, flags, new float2(0, ImGui.GetContentRegionAvail().Y));
        try
        {
            if (!table) return;
            ImGui.TableSetupColumn("CONTROL"u8, ImGuiTableColumnFlags.WidthFixed, 7.6f * em);
            ImGui.TableSetupColumn("ACTION / MEANING"u8, ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();

            BoundRow(InputAction.Forward, InputAction.Backward,
                "Raise / lower set speed (negative is reverse). Sticky holds it. Car coasts on release."u8);
            BoundRow(InputAction.Left, InputAction.Right, steering switch
            {
                SteerKeys.Crab => "Crab left / right (current steering mode)."u8,
                SteerKeys.Spin => "Pivot left / right (current steering mode)."u8,
                _ => "Steer left / right."u8,
            });
            DirectRow("Space"u8, InputAction.CameraUp, "Brake while held. In Car mode, release when stopped to hold the brake."u8);
            DirectRow("X"u8, InputAction.MainEngineShutdown, "Set speed to zero and hold the stop."u8);
            Row($"{DirectKey("H"u8, InputAction.TranslateForward)} / {DirectKey("N"u8, InputAction.TranslateBackward)}",
                "Raise / lower set speed by 0.5 m/s per press."u8);
            DirectRow("Left Shift"u8, InputAction.Sprint, "Full motor power, 3× faster speed changes, traction limit off."u8);
            BoundRow(InputAction.RollLeft, InputAction.RollRight, "Crab left / right."u8);
            BoundRow(InputAction.TranslateLeft, InputAction.TranslateRight, "Pivot left / right."u8);
            BoundRow(InputAction.TranslateDown, InputAction.TranslateUp, "Lower / raise sprung suspension."u8);
            DirectRow("T"u8, InputAction.ToggleStabilization, "Switch the rover on / off."u8);
            Row("Throttle bar"u8, "Click or drag to set speed. Scroll to step. Right-click to stop."u8);
            Row("Spin arrows"u8, "Hold either arrow for the same spin command as J or L (Translate Left/Right). Release to end the command."u8);
            Row("Crab claws"u8, "Hold to creep diagonally forward from a stop. Hover a disabled claw for its reason."u8);
            Row("PUSH / GRAVITY"u8, "Signed forces along the driving direction (N). Positive push moves you that way. Positive gravity opposes you, negative gravity helps. Both bars use the same scale."u8);
            Row("TRAC / STEER / HOLD"u8, "Toggle the traction limit, steering limit and automatic downhill brake. Red background means disabled; gold dot means an aid is intervening, gray means idle."u8);
            Row("SLIP / AIR"u8, "Gold indicates wheel slip or wheels off the ground. AIR counts wheels with no contact."u8);
            Row("Clock"u8, "Gold shows time compression is being limited while rover physics needs smaller steps."u8);
            Row("Wireframe cube"u8, "Toggle drawing ground clutter colliders. Gold means the collider outlines are visible."u8);
            Row("Lightning bolt"u8, "Click to switch rover power on or off, as T does. Gold is on; red is off."u8);
            Row("Camera"u8, "Inspect the wheels or suspension in a separate view."u8);
            Row("HUD layout"u8, "Drag the background to move. Drag the corner grip to resize."u8);
            Row("TELEM"u8, "Open wheel and force readings. Hover a wheel to find its position and matching controls. SETTINGS expands its wheel modes, steering, torque and steering-rate limits."u8);
            Row("RESET"u8, "Drop the rover upright. Arrows move relative to its nose (up is forward)."u8);
        }
        finally
        {
            if (table) ImGui.EndTable();
            ImGui.PopStyleColor(3);
            ImGui.PopStyleVar();
            ImGui.PopFont();
        }
    }

    private static void BoundRow(InputAction left, InputAction right, ImString action) =>
        Row($"{Input.GetAssignmentString(left)} / {Input.GetAssignmentString(right)}", action);

    private static void DirectRow(ImString key, InputAction binding, ImString action) =>
        Row(DirectKey(key, binding), action);

    private static ImString DirectKey(ImString key, InputAction action)
    {
        var current = Input.ValueOf(action);
        return current.Assigned && current != Input.DefaultBindings.GetValueOrDefault(action)
            ? $"{key} or {Input.GetAssignmentString(action)}" : key;
    }

    private static void Row(ImString hotkey, ImString action)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.PushStyleColor(ImGuiCol.Text, Lit);
        ImGui.TextWrapped(hotkey);
        ImGui.PopStyleColor();
        ImGui.TableNextColumn();
        ImGui.TextWrapped(action);
    }
}
