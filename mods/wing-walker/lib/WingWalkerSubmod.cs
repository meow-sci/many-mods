using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;

namespace MeowSci.WingWalkerLib;

/// <summary>
/// Discovery panel; posture and occupancy belong to native part and crew save data. <see cref="RenderContent"/>
/// draws inside a console-style window body (<c>ConsoleStyle.BeginBody</c> + <c>PushWidgetStyle</c>), which the
/// entry assembly's info window opens around it.
/// </summary>
public sealed class WingWalkerSubmod : ISubmod
{
    /// <summary>The editor category every part is listed under (<c>EditorTagDef</c> in WingWalker.xml).</summary>
    public const string EditorCategory = "Wing Walker";

    public string Name => "Wing Walker";
    public string Tooltip => "Attach seated or standing crew to any vehicle with external crew parts.";
    public void Initialize() { }
    public void Update(double dt) { }
    public void Dispose() { }

    public void RenderContent()
    {
        Section("Parts", first: true);
        Text("Place the parts from the editor's Wing Walker category.");
        Row("External Seat", "beach chair");
        Row("Standing Mount", "boot straps");
        Row("Beverage Cooler", "12 meals, 2 scrubbers");

        Section("Crew");
        Text("Assign a kitten in the part's Crew controls, or board its entry point during flight. "
            + "Use the crew portrait's EVA action to leave.");
        Muted("External Seat is a rainbow beach chair with a gold foil frame and white plastic armrests. Standing "
            + "Mount secures the kitten's boots with brown leather straps and keeps an upright pose, also while "
            + "paused. Both show helmeted crew.");

        Section("Supplies");
        Text("Supplies are finite; refill or connect life support before long missions. The "
            + "Beverage Cooler is a supplies locker; its Actuate slider opens the lid.");
        Row("Crew rendering", WingWalkerPatches.IsApplied ? "ready" : "unavailable");
    }

    /// <summary>The footer line: the last error with the warning mark, else that the mod is ready.</summary>
    public static void RenderFooter()
    {
        if (WingWalkerPatches.LastError is string error)
            ConsoleStyle.FooterWarning($"Wing Walker: {error}");
        else if (!WingWalkerPatches.IsApplied)
            ConsoleStyle.FooterWarning("Crew visibility support is unavailable. Check the game log.");
        else
            ConsoleStyle.FooterStatus("Ready", pending: false);
    }

    private static void Section(string title, bool first = false)
    {
        if (!first)
        {
            Gap();
            Gap();
        }
        ConsoleWidgets.RegionHeader(title);
        Gap();
    }

    private static void Row(string label, string value)
    {
        ConsoleWidgets.BeginRow(label);
        ConsoleWidgets.ValueText(value);
        ConsoleWidgets.EndRow();
    }

    private static void Text(string text) => ImGui.TextWrapped(text);

    private static void Muted(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    private static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));
}
