using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;

namespace MeowSci.KsaAbstractions;

/// <summary>
/// The window of a submod's development host (the <c>&lt;name&gt;/Mod.cs</c> adapters): the submod's page in the same
/// console style as the Unscience Toolbox, then its floating windows.
/// </summary>
public static class SubmodWindow
{
    /// <summary>The signature every unscience window shows at the left of its title strip.</summary>
    public const string Signature = "MSC-UNS";

    internal const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    /// <summary>Draws the submod's window when <paramref name="visible"/> (its X clears it), and its floating windows
    /// always.</summary>
    public static void Render(ISubmod submod, ref bool visible)
    {
        if (visible) Main(submod, ref visible);
        submod.RenderFloatingWindows();
    }

    private static void Main(ISubmod submod, ref bool visible)
    {
        string title = SubmodPage.TitleOf(submod).Title;
        if (!ConsoleStyle.BeginWindow("submod-" + submod.Name, title.ToUpperInvariant(), Signature, ref visible,
                ConsoleUi.InitialSize(40f, 44f), Flags)) return;
        try
        {
            ConsoleStyle.BeginBody("submod-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                if (SubmodPage.Draw(submod) is { } error) Console.WriteLine($"{submod.Name}: panel error: {error.Message}");
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
    }
}
