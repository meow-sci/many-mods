using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Contracts;
using Vector2 = System.Numerics.Vector2;
using static MeowSci.OutOfOptions.Rovers.RoverHud;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class RoverViews
{
    internal static float2 EyeCentre, PopupSize, ArrangeCentre, ResetLayoutCentre;
    internal static bool PopupVisible;
    private static ImGuiWindowPtr _picker;

    internal static void Eye(ImDrawListPtr draw, float2 viewportPos, float side, RoverInstance rover)
    {
        bool lit = ImGui.IsPopupOpen("Rover cameras"u8) || Choices.Any(view => view.Viewport != null);
        if (ActionButton(draw, viewportPos, new float2(side), side, lit, "##rover-cameras"u8, ""u8,
                "Inspect wheels and suspension"u8, out EyeCentre))
        {
            Prepare(rover);
            _error = null;
            ImGui.OpenPopup("Rover cameras"u8);
        }

        var centre = EyeCentre + viewportPos;
        var ink = lit ? Lit : Ink;
        float stroke = MathF.Max(1, .068f * side);
        float2 P(float x, float y) => centre + new float2(x, y) * side;
        Span<float2> outline = stackalloc float2[]
        {
            P(-.31f, -.15f), P(-.15f, -.15f), P(-.10f, -.23f), P(.09f, -.23f),
            P(.14f, -.15f), P(.31f, -.15f), P(.31f, .19f), P(-.31f, .19f),
        };
        draw.AddPolyline(outline, ink, ImDrawFlags.Closed, stroke);
        draw.AddCircle(P(0, .02f), side * .096f, ink, 20, stroke);
    }

    internal static void DrawPopup(RoverInstance rover, ImGuiViewportPtr viewport, float2 hudTop, float hudHeight, float em)
    {
        PopupVisible = false;
        ArrangeCentre = ResetLayoutCentre = new float2(float.NaN);
        if (!ImGui.IsPopupOpen("Rover cameras"u8)) return;
        int wheels = rover.Rig?.WheelCount ?? 0;
        int rows = Math.Max(1, Math.Max(wheels, Choices.Length - wheels));
        // A compact HUD can sit halfway up the screen. Use space beside it when a tall picker would
        // cross the menu bar or spawn a separate OS window at a negative coordinate.
        float top = MathF.Max(viewport.WorkPos.Y, viewport.Pos.Y + ImGui.GetFrameHeight());
        float bottom = viewport.WorkPos.Y + viewport.WorkSize.Y;
        float above = hudTop.Y - top, below = bottom - hudTop.Y - hudHeight;
        float left = hudTop.X - viewport.WorkPos.X, right = viewport.WorkSize.X - left - LastSize.X;
        float lines = 5.9f + rows * 1.9f;
        em = MathF.Min(em, MathF.Min(viewport.WorkSize.X / 21, (bottom - top) / lines));
        bool beside = lines * em > MathF.Max(above, below) && 20 * em <= MathF.Max(left, right);
        if (!beside) em = MathF.Min(em, MathF.Max(above, below) / lines);
        HudResize.PushFont(em);
        float gap = .25f * em, pad = .45f * em;
        var button = new float2(9.2f, 1.65f) * em;
        float line = ImGui.GetTextLineHeight();
        float width = 2 * (button.X + pad) + gap;
        float height = (rows + 1) * (button.Y + gap) + 2 * (line + pad + gap);
        float x = Math.Clamp(EyeCentre.X + viewport.Pos.X - width / 2,
            viewport.WorkPos.X, viewport.WorkPos.X + viewport.WorkSize.X - width);
        float y = above >= height + gap || above >= below ? hudTop.Y - gap - height : hudTop.Y + hudHeight + gap;
        if (beside)
        {
            x = right >= left ? hudTop.X + LastSize.X + gap : hudTop.X - gap - width;
            y = hudTop.Y + (hudHeight - height) * .5f;
        }
        ImGui.SetNextWindowPos(new float2(x, Math.Clamp(y, top, MathF.Max(top, bottom - height))), ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(new float2(width, height), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(pad));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, .2f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(gap));
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new float2(0, .5f));
        ImGui.PushStyleVarX(ImGuiStyleVar.FramePadding, ImGui.CalcTextSize("0"u8).X);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, Panel);
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Button, ButtonFill);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Track);
        bool open = ImGui.BeginPopup("Rover cameras"u8, ImGuiWindowFlags.NoScrollbar);
        try
        {
            if (!open) return;
            PopupVisible = true;
            _picker = ImGui.Internal.GetCurrentWindow();
            PopupSize = ImGui.GetWindowSize();
            if (!CanInspect(rover))
            {
                ImGui.Text("Camera views unavailable"u8);
                return;
            }
            if (!ReferenceEquals(rover, _rover))
            {
                ImGui.CloseCurrentPopup();
                return;
            }

            var start = ImGui.GetCursorScreenPos();
            for (int column = 0; column < 2; column++)
            {
                ImGui.SetCursorScreenPos(start + new float2(column * (button.X + gap), 0));
                ImGui.BeginGroup();
                ImGui.Text(column == 0 ? "WHEELS"u8 : "SUSPENSION"u8);
                if (column == 1 && wheels == Choices.Length) ImGui.TextDisabled("Fixed hubs"u8);
                for (int i = column == 0 ? 0 : wheels; i < (column == 0 ? wheels : Choices.Length); i++)
                {
                    var view = Choices[i];
                    bool active = view.Viewport != null;
                    if (active)
                    {
                        ImGui.PushStyleColor(ImGuiCol.Button, ConsoleStyle.Pending);
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Lit);
                        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Lit);
                        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.Panel);
                    }
                    ImGui.PushID(i);
                    bool clicked = ImGui.Button(view.Mount.Label, button);
                    view.Button = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport.Pos;
                    ImGui.PopID();
                    if (active) ImGui.PopStyleColor(4);
                    if (clicked) Toggle(view);
                }
                ImGui.EndGroup();
            }

            ImGui.SetCursorScreenPos(start + new float2(0, line + 2 * gap + rows * (button.Y + gap)));
            ImGui.BeginDisabled(Layout.Count == 0);
            try
            {
                if (ImGui.Button("Arrange cameras"u8, button)) Arrange(false);
                ArrangeCentre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport.Pos;
                ImGui.SetItemTooltip("Arrange all open rover and site cameras, keeping their sizes."u8);
                ImGui.SameLine(0, gap);
                if (ImGui.Button("Reset layout"u8, button)) Arrange(true);
                ResetLayoutCentre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - viewport.Pos;
                ImGui.SetItemTooltip("Restore the default sizes and positions of all open rover and site cameras."u8);
            }
            finally { ImGui.EndDisabled(); }
            // Keep the status baseline and window size identical even when the shared camera pool is full.
            ImGui.SetCursorScreenPos(start + new float2(0, line + 2 * gap + (rows + 1) * (button.Y + gap)));
            if (_error != null) ImGui.TextColored(new float4(1, .58f, .48f, 1), _error);
            else
            {
                int available = ViewportRegistry.AvailableSecondaryCount;
                if (available == 1) ImGui.Text("1 camera slot free"u8);
                else ImGui.Text($"{available} camera slots free");
            }
        }
        finally
        {
            if (open) ImGui.EndPopup();
            ImGui.PopStyleColor(5);
            ImGui.PopStyleVar(7);
            ImGui.PopFont();
        }
    }

    private static void Arrange(bool reset)
    {
        var viewport = ImGui.GetMainViewport();
        Layout.Arrange(CameraWork(viewport), MathF.Ceiling(.28f * ImGui.GetFontSize()), reset);
    }

    internal static CameraRect CameraWork(ImGuiViewportPtr viewport)
    {
        float menu = MathF.Max(0, ImGui.GetFrameHeight() - (viewport.WorkPos.Y - viewport.Pos.Y));
        return new(new Vector2(viewport.WorkPos.X, viewport.WorkPos.Y + menu),
            new Vector2(viewport.WorkSize.X, MathF.Max(1, viewport.WorkSize.Y - menu)));
    }

    internal static void DrawWindows()
    {
        bool canCycle = Array.Exists(Choices, view => view.Viewport == null);
        RoverView? cycling = null;
        int direction = 0;
        foreach (var view in Choices)
        {
            if (view.Viewport is not { } viewport || !view.Owns(viewport)) continue;
            try
            {
                int step = view.Draw(viewport, _picker, canCycle);
                if (step == 0) continue;
                cycling = view;
                direction = step;
            }
            catch (Exception ex) { Failed(view, ex); }
        }
        if (cycling != null)
        {
            try { Cycle(cycling, direction); }
            catch (Exception ex) { Failed(cycling, ex); }
        }
        _picker = default;
    }
}
