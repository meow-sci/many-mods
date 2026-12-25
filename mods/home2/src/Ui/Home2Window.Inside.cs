using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Inside tab: spawn, pop up, what is in the drum.</summary>
internal sealed partial class Home2Window
{
    private const int ListRows = 7;

    private static readonly string[] MotionNames = ["With the drum", "Floating"];
    private static readonly string[] PopNames = ["Selected", "Near kitten", "Everything"];

    /// <summary>What the pickers are set to: the window's own, and set by <c>home2.window</c>.</summary>
    public int What, Where, PopWhom;

    public float AngleDeg, PopHeightM = 10f, PopSidewaysMps;

    public bool Floating;

    /// <summary>The body picked in the list.</summary>
    public string? Selected;

    /// <summary>A place's own motion, when it is picked.</summary>
    public void SetPlace(int index)
    {
        Where = index;
        if (Mod.Spawns is not { } list) return;
        Floating = !list.Anchors[index].Corotate;
        AngleDeg = (float)list.Anchors[index].AngleDeg;
    }

    private void DrawInside(Status status)
    {
        if (status.Current is not { } drum)
        {
            ConsoleUi.Section("No drum yet", first: true);
            ConsoleUi.Hint("HOME2 is a drum 448 m across that turns twice a minute, so its inside wall is a floor with 1 g. "
                           + "This puts one into orbit and gives you control of it. The Drum tab has the choices.");
            ConsoleUi.Gap();
            if (ConsoleUi.Button("Launch a drum", ConsoleUi.FullWidth, ConsoleButton.Primary, "h2Quick"))
                WindowActions.Launch(null, DrumSpawner.DefaultAltitudeKm, Mod.Dims!.NominalRpm);
            Failure("launch");
            return;
        }
        DrawSpawn(status, drum);
        DrawPopUp(status, drum);
        DrawBodies(status);
        DrawCamera(status);
    }

    private static readonly string[] CameraNames = ["Level", "Turns with it"];

    private static void DrawCamera(Status status)
    {
        ConsoleUi.Section("Camera");
        int follows = status.Camera is { Follows: true } ? 1 : 0;
        if (status.Camera == null) ImGui.BeginDisabled();
        if (ConsoleUi.ChoiceRow("On what you control", "h2Camera", CameraNames, ref follows, "Level: up is away from the floor, or from the deck of the hub and spokes. "
                + "Turns with it: goes round with a ship, and swings in behind a kitten as it walks. The game's camera key switches too: these are its Surface and Chase."))
            WindowActions.CameraFollows(follows == 1);
        if (status.Camera == null) ImGui.EndDisabled();
        Failure("camera");
    }

    // ---- spawn --------------------------------------------------------------------------------------

    private void DrawSpawn(Status status, DrumLine drum)
    {
        if (Mod.Spawns is not { } list) return;
        ConsoleUi.Section("Spawn", first: true);
        if (status.Drums.Count > 1) PickDrum(status);
        What = Math.Clamp(What, 0, list.Items.Count - 1);
        Where = Math.Clamp(Where, 0, list.Anchors.Count - 1);
        Pick("What", "h2What", list.Items, i => i.Label, ref What);
        SpawnItem item = list.Items[What];
        int where = Where;
        if (item.DocksAtHub) PickEnd();
        else if (Pick("Where", "h2Where", list.Anchors, a => a.Label, ref where)) SetPlace(where);
        SpawnAnchor place = list.Anchors[Where];
        bool noAngle = place.AheadOfKitten != null || item.DocksAtHub;
        if (noAngle) ImGui.BeginDisabled();
        ConsoleUi.DragRow("Angle", "h2Angle", ref AngleDeg, 0f, 360f, 0.5f, 1, " deg", "Round the drum. Drag, or double-click to type.");
        if (noAngle) ImGui.EndDisabled();

        // On the floor only one makes sense: the floor goes by at 47 m/s.
        bool onFloor = place.Radius == null, noMotion = onFloor || item.DocksAtHub;
        int motion = Floating && !onFloor ? 1 : 0;
        if (noMotion) ImGui.BeginDisabled();
        if (ConsoleUi.ChoiceRow("Motion", "h2Motion", MotionNames, ref motion) && !noMotion) Floating = motion == 1;
        if (noMotion) ImGui.EndDisabled();
        float top = ImGui.GetCursorPosY();
        ConsoleUi.Hint(item.DocksAtHub ? "Docked to the sled at the hub of this end from the start. Undock it with its docking port's own menu."
            : MotionHint(place, motion == 1, DrumDims.RpmToOmega(drum.Rpm)));
        // Room for two lines whatever it says, so the buttons stay where they are.
        ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), top + 2f * ImGui.GetTextLineHeight() + ImGui.GetStyle().ItemSpacing.Y));
        ConsoleUi.Gap();

        SpawnAnchor chosen = place with { AngleDeg = AngleDeg, Corotate = onFloor || !Floating };
        float half = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Spawn", half, ConsoleButton.Primary, "h2Spawn")) Spawn(false);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Spawn and control", half, id: "h2SpawnControl")) Spawn(true);
        if (ConsoleUi.Button("Set of balls beside the kitten", ConsoleUi.FullWidth, id: "h2Balls",
                tip: "One of each weight in a row on the floor, 2 m in front of the kitten you control, or of the one nearest to the camera."))
            WindowActions.SpawnBalls(drum.Id);
        Failure("spawn");

        void Spawn(bool control)
        {
            if (item.DocksAtHub) WindowActions.SpawnDocked(drum.Id, item, End, control);
            else WindowActions.Spawn(drum.Id, item, chosen, control);
        }
    }

    private static string MotionHint(SpawnAnchor place, bool floating, double omega)
    {
        if (place.AheadOfKitten is { } ahead) return FormattableString.Invariant($"On the floor, {ahead:0.#} m in front of the kitten you control, or the one nearest to the camera.");
        if (place.Radius is not { } radius) return "On the floor. A taken spot moves it along to a free one.";
        double floor = Mod.Dims!.FloorRadiusM;
        if (radius >= floor || Math.Abs(place.X) > Mod.Dims.LengthM / 2.0 || radius < 1.0)
            return floating ? "Weightless, and still while the drum turns round it." : "Weightless, turning with the drum.";
        if (floating) return "Weightless while the drum turns round it. It drifts to the floor in a quarter of an hour or more.";
        // It leaves on a straight line, and meets a floor that is faster than it.
        double chord = Math.Sqrt(floor * floor - radius * radius);
        return omega < 1e-3 ? "Weightless: the drum does not turn."
            : FormattableString.Invariant($"Nothing holds it there: it drifts out and hits the floor after {chord / (omega * radius):0} s at up to {omega * chord:0} m/s. Floating keeps it there.");
    }

    // ---- pop up -------------------------------------------------------------------------------------

    private void DrawPopUp(Status status, DrumLine drum)
    {
        ConsoleUi.Section("Pop up");
        ConsoleUi.ChoiceRow("Who", "h2PopWho", PopNames, ref PopWhom, "The one picked in the list below, everything near the kitten, or everything in the drum.");
        ConsoleUi.DragRow("Height", "h2PopHeight", ref PopHeightM, 0.5f, 200f, 0.25f, 1, " m");
        ConsoleUi.DragRow("Sideways", "h2PopSide", ref PopSidewaysMps, -20f, 20f, 0.05f, 1, " m/s", "Along the drum; over 0 is towards end B.");
        bool paths = PathLines.Enabled;
        if (ConsoleUi.CheckboxRow("Show paths", "h2Paths", ref paths, "In the drum: solid where it flew, dashed where it should.")) PathLines.Enabled = paths;
        ConsoleUi.Gap();
        if (LandingRisk.Warning(DrumDims.RpmToOmega(drum.Rpm), Mod.Dims!.FloorRadiusM, PopHeightM, Goes(status)) is { } risk)
        {
            ConsoleUi.Warning(risk);
            ConsoleUi.Gap();
            _notice = true;
        }
        bool nobody = PopWhom == (int)PopUpTarget.One && status.Bodies.All(b => b.Id != Selected) || status.Bodies.Count == 0;
        if (ConsoleUi.Button("Pop up", ConsoleUi.FullWidth, id: "h2Pop", enabled: !nobody, tip: nobody ? "Pick something in the list first." : null))
            WindowActions.PopUp(drum.Id, (PopUpTarget)PopWhom, Selected, PopHeightM, PopSidewaysMps);
        Failure("pop");
    }

    /// <summary>What the button would push up as the pickers are.</summary>
    private List<LandingKind> Goes(Status status) => status.Bodies.Where(b => (PopUpTarget)PopWhom switch
    {
        PopUpTarget.One => b.Id == Selected,
        PopUpTarget.NearKitten => b.NearKitten,
        _ => true,
    }).Select(b => b.Kind).ToList();

    // ---- the list -----------------------------------------------------------------------------------

    private void DrawBodies(Status status)
    {
        ConsoleUi.Section("In and around the drum");
        BodyLine? selected = status.Bodies.FirstOrDefault(b => b.Id == Selected);
        DrawList(status.Bodies);
        ConsoleUi.Gap();
        float quarter = ConsoleUi.ButtonColumn(4);
        bool any = selected != null;
        if (ConsoleUi.Button("Look at", quarter, id: "h2Look", enabled: any)) WindowActions.LookAt(selected!.Id);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Control", quarter, id: "h2Control", enabled: any)) WindowActions.Control(selected!.Id);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Delete", quarter, ConsoleButton.Danger, "h2Delete", any)) WindowActions.Delete(selected!.Id);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Unpark all", quarter, id: "h2Unpark", enabled: status.Parked > 0,
                tip: "Parked things ride with the drum, which keeps time warp fast. This hands them back to the physics; what lies still parks again in a second."))
            WindowActions.UnparkAll();
        Failure("bodies");
    }

    private void DrawList(IReadOnlyList<BodyLine> bodies)
    {
        float row = ImGui.GetTextLineHeightWithSpacing();
        float pad = ConsoleStyle.ContentPaddingPx * 0.5f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ConsoleStyle.Inset);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(pad, pad));
        // Always as tall, so nothing under it moves.
        bool shown = ImGui.BeginChild("h2List", new float2(0f, row * ListRows + pad * 2f), ImGuiChildFlags.Borders);
        ImGui.PopStyleVar();
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(ConsoleStyle.ContentPaddingPx, ImGui.GetStyle().CellPadding.Y));
        if (shown)
        {
            if (bodies.Count == 0) ConsoleUi.Hint("Nothing here yet.");
            else if (ImGui.BeginTable("h2Bodies", 4, ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthStretch);
                foreach (string name in (string[])["state", "g", "slip"]) ImGui.TableSetupColumn(name);
                foreach (BodyLine body in bodies)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    if (ImGui.Selectable(body.Id + "##h2Body", body.Id == Selected, ImGuiSelectableFlags.SpanAllColumns)) Selected = body.Id;
                    if (ConsoleTrace.Enabled) ConsoleTrace.Record("h2Body-" + body.Id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    ImGui.TableNextColumn();
                    ImGui.PushStyleColor(ImGuiCol.Text, body.Phase == ParkPhase.Parked ? ConsoleStyle.Positive : ConsoleStyle.Pending);
                    ImGui.Text(body.State);
                    ImGui.PopStyleColor();
                    ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
                    ImGui.TableNextColumn();
                    ImGui.Text(body.FeltG);
                    ImGui.TableNextColumn();
                    ImGui.Text(body.Slip);
                    ImGui.PopStyleColor();
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
    }
}
