using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Launch;
using MeowSci.PreGame.Complex.Platform;
using MeowSci.Ui;

namespace MeowSci.PreGame.Complex.Ui;

/// <summary>
/// The platform's, the design station's and the dish's controls, drawn the same in the window's sections and in the right
/// click menus (docs/complex/integration.md, "Pointing and menus"). Every button calls the same method the harness calls.
/// </summary>
internal static class ComplexPanels
{
    private static readonly string[] RollButtons = ["To pad", "To VAB", "Stop"];
    private static readonly string[] EditorButton = ["Open"];
    private static readonly string[] SwitchButton = ["Switch"];
    private static readonly string[] DishButtons = ["Stow", "Track"];

    /// <summary>The last result line of a button here, for the window's footer.</summary>
    public static string? Message { get; private set; }

    public static bool MessageIsError { get; private set; }

    // ConsoleUi.Hint's presentation, taking the frame-local UTF-8 handler for changing values.
    internal static void LiveHint(ImString text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    public static string PlatformState(LaunchComplexSystem system)
    {
        if (system.Run is not { } run) return "no layout";
        string where = run.State switch
        {
            RunState.AtVab => "in the VAB",
            RunState.AtPad => "at the pad (LC-1)",
            RunState.Rolling => $"rolling {(run.Target > run.Distance ? "to the pad" : "to the VAB")}, {Math.Abs(run.Speed):F1} m/s, {run.Length - run.Distance:F0} m to the pad",
            _ => $"stopped {run.Distance:F0} m out",
        };
        return PlatformCarrier.Craft is { } craft ? $"{where}, with {craft.Id}" : where;
    }

    /// <summary>Rolls to the pad (0), the VAB (1) or stops (2); the result line.</summary>
    public static string Roll(LaunchComplexSystem system, int what)
    {
        if (system.Run is not { } run) return Say("No layout.", true);
        if (what == 2)
        {
            PlatformCarrier.Stop(system, "Stopped by hand.");
            return Say("Stopping.", false);
        }
        double target = what == 0 ? run.Length : 0;
        return PlatformCarrier.TryGo(system, target, out string? obstacle) ? Say(PlatformCarrier.Message ?? "Rolling.", false) : Say(obstacle ?? "It does not move.", true);
    }

    public static void Platform(LaunchComplexSystem system)
    {
        ConsoleUi.Readout("Platform", PlatformState(system));
        if (system.PlatformProblem != null) ConsoleUi.Warning(system.PlatformProblem);
        int pressed = ConsoleUi.ActionRow("Roll", "", "complex-roll", RollButtons);
        if (pressed >= 0) Roll(system, pressed);
        if (PlatformCarrier.FreshMessage(system) is { } said) ConsoleUi.Hint(said);
    }

    public static void Editor(LaunchComplexSystem system)
    {
        if (ConsoleUi.ActionRow("Vehicle editor", "", "complex-editor", EditorButton,
                tip: "Opens the vehicle editor for the kitten you control; a launch puts the craft on the platform in the VAB and gives you the kitten back.") == 0)
        {
            try { Say(EditorVisit.Open(system), false); }
            catch (Exception ex) { Say(ex.Message, true); }
        }
        if (EditorVisit.Launched is { IsDisposed: false } launched && !ReferenceEquals(Program.ControlledVehicle, launched)
            && ConsoleUi.ActionRow($"Switch to {launched.Id}", "", "complex-switch", SwitchButton) == 0)
        {
            try { Say(EditorVisit.SwitchToLaunched(), false); }
            catch (Exception ex) { Say(ex.Message, true); }
        }
        if (system.LaunchProblem != null) ConsoleUi.Warning(system.LaunchProblem);
    }

    public static void Dish(LaunchComplexSystem system)
    {
        var dish = system.Dish;
        var motion = dish.Motion;
        string motionLabel = dish.Tracking ? "Tracking" : motion.IsMoving ? "Turning" : "Pointing";
        ConsoleUi.Readout(motionLabel, $"Altitude {motion.Altitude:F1}°, Azimuth {motion.Azimuth:F1}°");
        float altitude = (float)motion.TargetAltitude, azimuth = (float)motion.TargetAzimuth;
        if (ConsoleUi.SliderRow("Altitude", "complex-dish-alt", ref altitude, (float)DishMotion.MinimumAltitude, 90, 0))
            dish.AimAltitude(altitude, motion.TargetAzimuth);
        if (ConsoleUi.SliderRow("Azimuth", "complex-dish-az", ref azimuth, 0, 360, 0))
            dish.AimAltitude(motion.TargetAltitude, azimuth);
        int pressed = ConsoleUi.ActionRow("Dish", "", "complex-dish", DishButtons,
            tip: "Stow points it straight up; Track follows the craft you control while it is above the horizon.");
        if (pressed == 0) { dish.Stow(); Say("The dish stows.", false); }
        else if (pressed == 1) { dish.Track(true); Say("The dish tracks the controlled craft.", false); }
        bool lights = dish.LightsEnabled;
        if (ConsoleUi.CheckboxRow("Lights", "complex-dish-lights", ref lights, tip: "Switches the observatory's night lights."))
            dish.LightsEnabled = lights;
    }

    internal static string Say(string text, bool error)
    {
        Message = text;
        MessageIsError = error;
        return text;
    }
}
