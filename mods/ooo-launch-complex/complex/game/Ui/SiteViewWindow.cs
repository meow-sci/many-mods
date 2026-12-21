using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.Ui;
using Vector2 = System.Numerics.Vector2;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static partial class SiteViews
{
    internal static CameraRect CameraWork(ImGuiViewportPtr viewport)
    {
        float menu = MathF.Max(0, ImGui.GetFrameHeight() - (viewport.WorkPos.Y - viewport.Pos.Y));
        return new(new Vector2(viewport.WorkPos.X, viewport.WorkPos.Y + menu),
            new Vector2(viewport.WorkSize.X, MathF.Max(1, viewport.WorkSize.Y - menu)));
    }

    private static void UpdateHudObstacle()
    {
        if (!ComplexHud.Visible || !Program.DrawUI || (!ComplexHud.Expanded && !ComplexHud.Placement.FloatingButtonShown))
        {
            Layout.Avoid(CameraGroup.Site, null);
            return;
        }
        var viewport = ImGui.GetMainViewport();
        var size = ComplexHud.Expanded ? ComplexHud.Size : ComplexHud.LauncherSize;
        var corner = viewport.Pos + (ComplexHud.Expanded ? ComplexHud.Corner : ComplexHud.LauncherCentre - size * .5f);
        Layout.Avoid(CameraGroup.Site, new CameraRect(new Vector2(corner.X, corner.Y), new Vector2(size.X, size.Y)));
    }

    internal static void Arrange(bool reset)
    {
        UpdateHudObstacle();
        Layout.Arrange(CameraWork(ImGui.GetMainViewport()), MathF.Ceiling(.28f * ImGui.GetFontSize()), reset);
    }

    private sealed partial class Window
    {
        private readonly string _id = $"ooo-launch-complex-site-camera-{slot}";
        private bool _justOpened;
        private int2 _pending;
        private int _stableFrames;
        internal float2 Title, Size, Picture, Grip, CloseButton, Previous, Next, InitialSize;
        internal float2 Corner;

        internal void Draw()
        {
            var main = ImGui.GetMainViewport();
            var work = main.WorkSize;
            if (work.X < 64 || work.Y < 64) return;
            float em = ImGui.GetFontSize();
            float edge = MathF.Ceiling(.28f * em);
            float chrome = ConsoleStyle.TitlebarHeight + ConsoleStyle.FooterHeight;
            float width = MathF.Min(26 * em, .34f * work.X);
            var initial = new float2(width, MathF.Min(.42f * work.Y, width * .6f + chrome));
            var minimum = new float2(MathF.Min(17 * em, width), MathF.Min(chrome + 5 * em, initial.Y));
            ImGui.SetNextWindowSizeConstraints(minimum, work - new float2(32));
            var placement = Layout.Prepare(this, CameraGroup.Site, slot, new Vector2(initial.X, initial.Y), CameraWork(main), edge);
            if (placement is { } planned)
                ImGui.SetNextWindowPos(new float2(planned.Bounds.Position.X, planned.Bounds.Position.Y), ImGuiCond.Always);
            bool resizeWindow = placement is { Resize: true };
            if (resizeWindow) initial = new float2(placement!.Value.Bounds.Size.X, placement.Value.Bounds.Size.Y);

            bool open = true;
            const ImGuiWindowFlags flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
                | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing;
            if (ConsoleStyle.BeginWindow(_id, Shots[Index].Title, "OWW", ref open, initial, flags,
                    resizeWindow ? ImGuiCond.Always : ImGuiCond.FirstUseEver))
            {
                try
                {
                    if (_justOpened && !ComplexHud.CameraPicker.IsNull())
                        ImGui.Internal.BringWindowToDisplayBehind(ImGui.Internal.GetCurrentWindow(), ComplexHud.CameraPicker);
                    var layout = ConsoleStyle.CurrentLayout;
                    var close = ConsoleUi.CloseButton();
                    CloseButton = (close.Min + close.Max) * .5f - main.Pos;
                    Title = layout.TitlebarPos + layout.TitlebarSize * .5f - main.Pos;
                    Size = layout.WindowSize;
                    Corner = layout.WindowPos - main.Pos;
                    Layout.Observe(this, new CameraRect(new Vector2(layout.WindowPos.X, layout.WindowPos.Y), new Vector2(Size.X, Size.Y)));
                    if (_justOpened) InitialSize = Size;
                    Grip = layout.WindowPos + Size - main.Pos - new float2(4);
                    var size = layout.BodySize - new float2(2 * edge);
                    if (open && size.X >= 16 && size.Y >= 16)
                    {
                        ConsoleStyle.BeginBody("site-camera-image", layout.BodyPos + new float2(edge), size, flags);
                        try { DrawImage(Viewport!, main.Pos); }
                        finally { ConsoleStyle.EndBody(); }
                    }
                    ConsoleStyle.BeginFooter();
                    try { DrawFooter(main.Pos); }
                    finally { ConsoleStyle.EndFooter(); }
                }
                finally { ConsoleStyle.EndWindow(); }
                _justOpened = false;
            }
            if (!open) Close();
        }

        private void DrawImage(IGameViewport viewport, float2 origin)
        {
            var min = ImGui.GetCursorScreenPos();
            var size = ImGui.GetContentRegionAvail();
            if (size.X < 16 || size.Y < 16) return;
            // Match KSA's ten stable frames before a GPU rebuild during a drag.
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
            Turn(ImGui.GetIO().MouseDelta * (Shots[Index].Fov / size.Y));
        }

        private void DrawFooter(float2 origin)
        {
            float side = ConsoleWidgets.ButtonHeight;
            if (Chevron(-1, side, origin, out Previous)) Cycle(-1);
            ImGui.SameLine(0, .16f * side);
            if (Chevron(1, side, origin, out Next)) Cycle(1);

            const string hint = "Drag to look around";
            ConsoleStyle.PushValueFont();
            float width = ImGui.CalcTextSize(hint).X;
            ConsoleStyle.PopFont();
            if (ImGui.GetContentRegionAvail().X > width + 2.6f * side)
            {
                ConsoleStyle.FooterRightAlign(width);
                ConsoleStyle.FooterStatus(hint, pending: false);
            }
        }

        private static bool Chevron(int step, float side, float2 origin, out float2 button)
        {
            bool clicked = ConsoleWidgets.Button("", step < 0 ? "previous" : "next", new float2(side));
            var centre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f;
            button = centre - origin;
            bool hover = ImGui.IsItemHovered();
            if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            float x = step * .14f * side, y = .20f * side;
            Span<float2> points = stackalloc float2[]
            {
                centre + new float2(-x, -y), centre + new float2(x, 0), centre + new float2(-x, y),
            };
            ImGui.GetWindowDrawList().AddPolyline(points, hover ? ConsoleStyle.PendingU32 : ConsoleStyle.TextPrimaryU32,
                ImDrawFlags.None, MathF.Max(1, .07f * side));
            ConsoleWidgets.ItemTooltip(step < 0 ? "Previous camera view" : "Next camera view");
            return clicked;
        }
    }
}
