using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.PreGame.Complex.Editor;

/// <summary>
/// VERTICAL / HORIZONTAL in the vehicle editor's camera toolbar (design "Building in the VAB"): how a new part lies in the hand.
/// Vertical is the game's way (part +X along craft +X, up). Horizontal lays it along the craft's forward direction, part +X
/// along craft +Z, so up stays up and a rover launches the right way round. Parts made for rovers (editor tag <c>Rovers</c>, or
/// an id in any enabled mod's <c>RoverParts/*.json</c>) already lie right and are left alone. A postfix on
/// <c>VehicleEditor.SpawnPart</c> turns the first part of a craft (the whole tree, <c>PartTree.SetRootPose</c>) or the part now
/// held (<c>Part.GrabbedUserRotation</c>, which snapping to a connector replaces as it always does). The choice is remembered
/// per design name for the session and in the save (<see cref="ByDesign"/>). Main thread.
/// </summary>
internal static class BuildDirection
{
    private static readonly string[] Labels = ["VERTICAL", "HORIZONTAL"];
    private static readonly string[] ShortLabels = ["VERT", "HORIZ"];
    private static readonly EditorTag RoverTag = new("Rovers");
    private static HashSet<string>? _roverIds;
    private static Func<float>? _labelWidth;
    private static string? _designSeen;
    private static int _failures;

    public static bool Installed { get; private set; }

    public static string? Problem { get; private set; }

    /// <summary>New parts lie along the craft's forward direction.</summary>
    public static bool Horizontal { get; set; }

    /// <summary>The choice per design name (saved with the complex's section).</summary>
    public static Dictionary<string, bool> ByDesign { get; } = new(StringComparer.Ordinal);

    /// <summary>Parts turned so far (for the harness).</summary>
    public static int Turned { get; private set; }

    /// <summary>Asmb rotation that lays part +X along craft +Z, keeping craft +X up.</summary>
    public static doubleQuat Lying { get; private set; } = doubleQuat.Identity;

    public static void Install(Harmony harmony)
    {
        var spawn = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.SpawnPart))
            ?? throw new MissingMethodException("VehicleEditor.SpawnPart is gone");
        var ui = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.OnDrawUi), [typeof(IGameViewport)])
            ?? throw new MissingMethodException("VehicleEditor.OnDrawUi(IGameViewport) is gone");
        var width = AccessTools.Method(typeof(VehicleEditor), "GetCameraToolbarSegmentLabelWidth")
            ?? throw new MissingMethodException("VehicleEditor.GetCameraToolbarSegmentLabelWidth is gone");
        _labelWidth = AccessTools.MethodDelegate<Func<float>>(width);
        // Which of the two quarter turns about craft +Y takes part +X to craft +Z (the quaternion's sign convention is the game's).
        var a = doubleQuat.CreateFromAxisAngle(double3.UnitY, -Math.PI / 2);
        var b = doubleQuat.CreateFromAxisAngle(double3.UnitY, Math.PI / 2);
        Lying = double3.UnitX.Transform(a).Z > 0.99 ? a : b;
        if (double3.UnitX.Transform(Lying).Z < 0.99) throw new InvalidOperationException("no quarter turn lays +X along +Z");
        harmony.Patch(spawn, postfix: new HarmonyMethod(typeof(BuildDirection), nameof(AfterSpawnPart)));
        harmony.Patch(ui, postfix: new HarmonyMethod(typeof(BuildDirection), nameof(AfterDrawUi)));
        Installed = true;
    }

    /// <summary>A rover part, made lying: editor tag Rovers, or named in any enabled mod's RoverParts/*.json.</summary>
    public static bool IsRoverPart(PartTemplate template)
    {
        if (template.HasEditorTag(RoverTag)) return true;
        _roverIds ??= ReadRoverIds();
        return _roverIds.Contains(template.Id);
    }

    private static HashSet<string> ReadRoverIds()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (mod, folder) in ModFolders.Enabled())
        {
            string dir = Path.Combine(folder, "RoverParts");
            if (!Directory.Exists(dir)) continue;
            foreach (string file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    foreach (var group in doc.RootElement.EnumerateObject())
                        if (group.Value.ValueKind == JsonValueKind.Object)
                            foreach (var part in group.Value.EnumerateObject())
                                if (part.Value.ValueKind == JsonValueKind.Object) ids.Add(part.Name);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"pre-game: launch-complex: {mod}: {Path.GetFileName(file)} skipped: {ex.Message}");
                }
            }
        }
        return ids;
    }

    private static void AfterSpawnPart(VehicleEditor __instance, PartTemplate partTemplate)
    {
        if (!Horizontal || _failures >= 3) return;
        try
        {
            if (IsRoverPart(partTemplate)) return;
            if (__instance.Highlighted is { Grabbed: true } held && ReferenceEquals(held.Template, partTemplate))
            {
                held.GrabbedUserRotation = Lying;
                Turned++;
                return;
            }
            if (__instance.EditingSpace.Parts is { } tree && ReferenceEquals(tree.Root.Template, partTemplate) && tree.Root.TreeParent == null)
            {
                tree.SetRootPose(tree.Root.PositionParentAsmb, Lying);
                Turned++;
            }
        }
        catch (Exception ex)
        {
            if (++_failures >= 3) Problem = "horizontal building is off after three failures: " + ex.Message;
            Console.WriteLine("pre-game: launch-complex: laying a part down failed: " + ex.Message);
        }
    }

    private static void AfterDrawUi(VehicleEditor __instance)
    {
        if (_failures >= 3 || _labelWidth == null) return;
        try
        {
            string design = __instance.EditingSpace.Id ?? "";
            if (design != _designSeen)
            {
                _designSeen = design;
                if (ByDesign.TryGetValue(design, out bool saved)) Horizontal = saved;
            }
            DrawToggle(__instance);
        }
        catch (Exception ex)
        {
            if (++_failures >= 3) Problem = "the build direction toggle is off after three failures: " + ex.Message;
            Console.WriteLine("pre-game: launch-complex: the build direction toggle failed: " + ex.Message);
        }
    }

    /// <summary>
    /// Appended to the game's own "##CameraToolbar" window (ImGui adds to a window begun twice in a frame), in its second row
    /// beside CENTER OF MASS, laid out with the game's own numbers.
    /// </summary>
    private static void DrawToggle(VehicleEditor editor)
    {
        var style = ImGui.GetStyle();
        float label = _labelWidth!();
        float chip = label * 2f;
        float frame = ConsoleStyle.FrameHeightPx;
        float navBall = ImGui.GetTextLineHeightWithSpacing() * 4.5f;
        float rowsWidth = chip * 2f + style.ItemSpacing.X * 2f + navBall;
        if (!ImGui.Begin("##CameraToolbar", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollWithMouse))
        {
            ImGui.End();
            return;
        }
        float contentWidth = ImGui.GetWindowSize().X - style.WindowPadding.X * 2f;
        float x2 = style.WindowPadding.X + contentWidth - rowsWidth;
        float firstRow = style.WindowPadding.Y + (navBall - frame * 2f - style.ItemSpacing.Y) * 0.5f;
        float x = x2 + label + style.ItemSpacing.X;
        float width = chip * 2f + style.ItemSpacing.X - label - style.ItemSpacing.X;
        ImGui.SetCursorPos(new float2(x, firstRow + frame + style.ItemSpacing.Y));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, float2.Zero);
        ImGui.BeginChild("BuildDirectionSeg", new float2(width, frame), ImGuiChildFlags.None,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoBackground);
        ConsoleStyle.PushLabelFont();
        bool fits = ImGui.CalcTextSize(Labels[1]).X + 6f <= width * 0.5f;
        ConsoleStyle.PopFont();
        int pressed = ConsoleWidgets.Segmented("BuildDirection", fits ? Labels : ShortLabels, Horizontal ? 1 : 0);
        bool hovered = ImGui.IsItemHovered();
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.End();
        if (pressed >= 0 && (pressed == 1) != Horizontal)
        {
            Horizontal = pressed == 1;
            ByDesign[editor.EditingSpace.Id ?? ""] = Horizontal;
        }
        if (hovered)
            ImGuiHelper.DrawTooltip(Horizontal
                ? "Build direction: Horizontal, new parts lie along the craft's forward axis (click for Vertical)"
                : "Build direction: Vertical, new parts stand upright (click for Horizontal)");
    }
}
