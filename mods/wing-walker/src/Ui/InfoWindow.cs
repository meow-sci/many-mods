using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.WingWalkerLib;

namespace MeowSci.WingWalker.Ui;

/// <summary>
/// The Wing Walker information window opened from StarMap's Mods menu, in the game's console style
/// (<see cref="ConsoleStyle"/> shell with the <c>MSC-WWK</c> signature, <see cref="ConsoleWidgets"/> inside), the
/// look Spacecat Spiff and Influenced share. Game thread only.
/// </summary>
internal sealed class InfoWindow
{
    internal const string Signature = "MSC-WWK";

    private readonly WingWalkerSubmod _submod;

    public InfoWindow(WingWalkerSubmod submod) => _submod = submod;

    public bool Visible { get; set; }

    /// <summary>Whether the mod started; when it did not, the body says so instead of the help text.</summary>
    public bool Initialized { get; set; }

    /// <summary>Frames the console shell was drawn (the harness reads it to see the window is really up).</summary>
    public static long DrawnFrames { get; private set; }

    public static void ResetDrawnFrames() => DrawnFrames = 0;

    public void Toggle() => Visible = !Visible;

    public void Draw()
    {
        if (!Visible) return;
        var viewport = ImGui.GetMainViewport();
        var workSize = viewport.WorkSize;
        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowPos(viewport.WorkPos + workSize * 0.5f, ImGuiCond.FirstUseEver, new float2(0.5f, 0.5f));
        bool open = Visible;
        var initial = new float2(MathF.Min(28f * em, workSize.X), MathF.Min(30f * em, workSize.Y));
        if (!ConsoleStyle.BeginWindow("wing-walker", "WING WALKER", Signature, ref open, initial))
            return; // it has already ended the window
        try
        {
            DrawnFrames++;
            ConsoleStyle.BeginBody("wing-walker-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                if (Initialized) _submod.RenderContent();
                else ImGui.TextWrapped("Wing Walker failed to start. Check the game log.");
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            if (Initialized) WingWalkerSubmod.RenderFooter();
            else ConsoleStyle.FooterWarning("Not started");
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) Visible = false;
    }
}
