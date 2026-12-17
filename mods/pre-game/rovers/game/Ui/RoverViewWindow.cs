using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PreGame.Rovers;

internal sealed partial class RoverView
{
    private readonly string _id = $"pregame-rover-camera-{mount.Part}";
    private bool _justOpened;
    private int2 _pending;
    private int _stableFrames;
    internal float2 Button, Picture, CloseButton, Grip, Title, Size, PreviousView, NextView;

    internal int Draw(IGameViewport viewport, ImGuiWindowPtr picker, bool canCycle)
    {
        var main = ImGui.GetMainViewport();
        var work = main.WorkSize;
        float em = ImGui.GetFontSize();
        float edge = MathF.Ceiling(.28f * em);
        float chrome = ConsoleStyle.TitlebarHeight + ConsoleStyle.FooterHeight;
        float width = MathF.Min(26 * em, .36f * work.X);
        var initial = new float2(width, MathF.Min(.43f * work.Y, width * .63f + chrome));
        var minimum = new float2(MathF.Min(17 * em, width), MathF.Min(chrome + 5 * em, initial.Y));
        ImGui.SetNextWindowSizeConstraints(minimum, work - new float2(32));
        if (_justOpened)
        {
            // First row at opposite corners, next row below it. Leave the driving HUD accessible.
            float x = Slot % 2 == 0 ? edge : work.X - initial.X - edge;
            float y = MathF.Max(0, ImGui.GetFrameHeight() - (main.WorkPos.Y - main.Pos.Y))
                + edge + (initial.Y + edge) * (Slot / 2);
            var hud = main.Pos + RoverHud.Corner - main.WorkPos;
            if (x < hud.X + RoverHud.LastSize.X && x + initial.X > hud.X
                && y < hud.Y + RoverHud.LastSize.Y && y + initial.Y > hud.Y)
            {
                // Compact screens put the HUD midway up the left edge. Keep that edge clear.
                float beside = hud.X + RoverHud.LastSize.X + edge;
                x = beside + initial.X < work.X ? beside : hud.X - initial.X - edge;
            }
            x = Math.Clamp(x, 0, work.X - initial.X);
            y = Math.Clamp(y, 0, work.Y - initial.Y);
            ImGui.SetNextWindowPos(main.WorkPos + new float2(x, y), ImGuiCond.Always);
        }
        bool open = true;
        int direction = 0;
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing;
        if (ConsoleStyle.BeginWindow(_id, _title, "PSSPS", ref open, initial, flags,
                _justOpened ? ImGuiCond.Always : ImGuiCond.FirstUseEver))
        {
            try
            {
                // Place the new feed immediately behind its picker, above stock flight gauges.
                if (_justOpened && !picker.IsNull())
                    ImGui.Internal.BringWindowToDisplayBehind(ImGui.Internal.GetCurrentWindow(), picker);
                var layout = ConsoleStyle.CurrentLayout;
                var close = ConsoleUi.CloseButton();
                CloseButton = (close.Min + close.Max) * .5f - main.Pos;
                Title = layout.TitlebarPos + layout.TitlebarSize * .5f - main.Pos;
                Size = layout.WindowSize;
                Grip = layout.WindowPos + Size - main.Pos - new float2(4);
                var picture = layout.BodySize - new float2(2 * edge);
                if (open && picture.X >= 16 && picture.Y >= 16)
                {
                    ConsoleStyle.BeginBody("rover-camera-body", layout.BodyPos + new float2(edge), picture, flags);
                    try { DrawPicture(viewport, main.Pos); }
                    finally { ConsoleStyle.EndBody(); }
                }
                ConsoleStyle.BeginFooter();
                try { direction = DrawFooter(main.Pos, open && canCycle); }
                finally { ConsoleStyle.EndFooter(); }
            }
            finally { ConsoleStyle.EndWindow(); }
            _justOpened = false;
        }
        if (!open) Close();
        return direction;
    }

    private int DrawFooter(float2 origin, bool canCycle)
    {
        float side = ConsoleWidgets.ButtonHeight;
        bool previous = Chevron(-1, side, origin, canCycle, out PreviousView);
        ImGui.SameLine(0, .16f * side);
        bool next = Chevron(1, side, origin, canCycle, out NextView);

        const string hint = "Drag to look around";
        ConsoleStyle.PushValueFont();
        float width = ImGui.CalcTextSize(hint).X;
        ConsoleStyle.PopFont();
        var footer = ConsoleStyle.CurrentLayout;
        float room = footer.FooterPos.X + footer.FooterSize.X - ConsoleStyle.FooterHorizontalPaddingPx
            - ImGui.GetItemRectMax().X - .25f * side;
        if (room >= width)
        {
            ConsoleStyle.FooterRightAlign(width);
            ConsoleStyle.FooterStatus(hint, pending: false);
        }
        return previous ? -1 : next ? 1 : 0;
    }

    private static bool Chevron(int direction, float side, float2 origin, bool enabled, out float2 button)
    {
        ImGui.BeginDisabled(!enabled);
        bool clicked = ConsoleWidgets.Button("", direction < 0 ? "previous-camera" : "next-camera", new float2(side));
        var centre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f;
        button = centre - origin;
        bool hovered = enabled && ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        var color = enabled ? (hovered ? RoverHud.Lit : RoverHud.Ink) : RoverHud.Dim;
        float x = direction * .14f * side;
        float y = .20f * side;
        Span<float2> points = stackalloc float2[]
        {
            centre + new float2(-x, -y), centre + new float2(x, 0), centre + new float2(-x, y),
        };
        ImGui.GetWindowDrawList().AddPolyline(points, color, ImDrawFlags.None, MathF.Max(1, .07f * side));
        ImGui.EndDisabled();
        ConsoleWidgets.ItemTooltip(direction < 0 ? "Previous camera view" : "Next camera view");
        return clicked;
    }

    private void DrawPicture(IGameViewport viewport, float2 origin)
    {
        var min = ImGui.GetCursorScreenPos();
        var size = ImGui.GetContentRegionAvail();
        if (size.X < 16 || size.Y < 16) return;
        // Rebuilding blocks on the GPU. Request the first size once, then wait for ten stable frames after a resize.
        var pixels = ViewportEx.FitWithin(new int2((int)size.X, (int)size.Y), Program.MainViewport.Size);
        if (_pending != pixels || viewport.Size == pixels) _stableFrames = 0;
        _pending = pixels;
        if (pixels != viewport.Size && (_justOpened || ++_stableFrames == 10)) viewport.RequestResize(pixels);

        viewport.SetPosition(min);
        viewport.ImGuiId = ImGui.GetWindowViewport().ID;
        ImGui.Image(viewport.ImGuiTexture, size, (float2?)null, (float2?)null);
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##turn-camera"u8, size);
        Picture = min + size * .5f - origin;
        bool active = ImGui.IsItemActive();
        if (ImGui.IsItemHovered() || active) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        if (!active || ImGui.IsItemActivated()) return;
        var delta = ImGui.GetIO().MouseDelta * (InspectionView.FieldOfView / size.Y);
        Yaw = MathF.IEEERemainder(Yaw + delta.X, 360);
        Pitch = Math.Clamp(Pitch - delta.Y, -InspectionView.MaxPitch, InspectionView.MaxPitch);
    }
}
