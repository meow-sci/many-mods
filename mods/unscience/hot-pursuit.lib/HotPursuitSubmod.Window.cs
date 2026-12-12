using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.HotPursuitLib;

public sealed partial class HotPursuitSubmod
{
    /// <summary>
    /// KSA 6067 draws a secondary viewport's picture at its window's content size (<c>GameViewport.DrawImGui</c>,
    /// <c>DisplaySize</c>), and only a viewport that allows resizing lets that window size drive the render size.
    /// Hot Pursuit keeps resizing off and sets the feed size itself, so the stock window kept the size of its
    /// first frames and a resized feed (another aspect or size) was drawn stretched into it. After every frame
    /// this grows or shrinks each feed's window by the difference between its content region and the feed, so
    /// the picture is drawn 1:1 again (ImGui applies the size at the window's next Begin).
    /// </summary>
    private void FitFeedWindows()
    {
        foreach (var entry in _cameras)
        {
            if (entry.Viewport is not { } viewport || !entry.Visible)
                continue;
            var feed = viewport.Size;
            if (feed.X <= 0 || feed.Y <= 0 || viewport.PendingSize.X > 0 || viewport.PendingSize.Y > 0)
                continue;
            var window = ImGui.Internal.FindWindowByName(viewport.Name);
            if (window.IsNull() || window.Collapsed)
                continue;
            var region = window.ContentRegionRect;
            var content = region.Max - region.Min;
            var delta = new float2(feed.X - content.X, feed.Y - content.Y);
            if (MathF.Abs(delta.X) < 0.5f && MathF.Abs(delta.Y) < 0.5f)
                continue;
            ImGui.SetWindowSize(viewport.Name, window.Size + delta);
        }
    }
}
