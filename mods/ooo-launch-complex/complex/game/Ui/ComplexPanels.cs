using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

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
                tip: "Opens the vehicle editor for the kitten you control; a launch puts the craft on the platform wherever it stands, stopping it if rolling and gives you the kitten back.") == 0)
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

    public static int Dish(LaunchComplexSystem system)
    {
        var dish = system.Dish;
        var motion = dish.Motion;
        var report = dish.ReadStatus(system);
        string state = report.State switch
        {
            DishControl.AimState.BelowHorizon => "Below horizon",
            DishControl.AimState.TravelLimit => "Travel limit",
            _ => report.State.ToString(),
        };
        ConsoleUi.Readout("Status", state);
        ConsoleUi.Readout("Current", $"Alt {motion.Altitude:F1}°, Az {motion.Azimuth:F1}°");
        bool tracking = dish.Tracking;
        float altitude = (float)motion.TargetAltitude, azimuth = (float)motion.TargetAzimuth;
        if (ConsoleUi.SliderRow("Altitude", "complex-dish-alt", ref altitude, (float)DishMotion.MinimumAltitude, 90, 0))
            dish.AimAltitude(altitude, motion.TargetAzimuth);
        if (ConsoleUi.SliderRow("Azimuth", "complex-dish-az", ref azimuth, 0, 360, 0))
            dish.AimAltitude(motion.TargetAltitude, azimuth);
        int pressed = ConsoleUi.ActionRow("Dish", "", "complex-dish", DishButtons,
            tip: "Stow points it straight up. Track follows the controlled craft within the dish's 30–90° altitude range.");
        if (pressed == 0) { dish.Stow(); Say("Dish stow requested.", false); }
        else if (pressed == 1) { dish.Track(true); Say("Dish tracking requested.", false); }
        bool lights = dish.LightsEnabled;
        if (ConsoleUi.CheckboxRow("Lights", "complex-dish-lights", ref lights, tip: "Switches the observatory's night lights."))
        {
            dish.LightsEnabled = lights;
            Say(lights ? "Dish night lights enabled." : "Dish night lights disabled.", false);
        }
        // Variable tracking detail sits below the stable slider and button positions.
        if (tracking)
        {
            ConsoleUi.Readout("Track target", report.Target ?? "None");
            if (report.Reason != null) ConsoleUi.Hint(report.Reason);
        }
        if (report.Requested is { } requested)
        {
            ConsoleUi.Readout("Requested", $"Alt {requested.Altitude:F1}°, Az {requested.Azimuth:F1}°");
            if (tracking) ConsoleUi.Readout("Reachable", $"Alt {requested.ReachableAltitude:F1}°, Az {requested.Azimuth:F1}°");
        }
        else ConsoleUi.Readout("Last aim", $"Alt {motion.TargetAltitude:F1}°, Az {motion.TargetAzimuth:F1}°");
        return !tracking ? 0 : report.Requested == null ? 2 : 1;
    }

    internal static string Say(string text, bool error)
    {
        Message = text;
        MessageIsError = error;
        return text;
    }

    internal static void ClearIf(string? text)
    {
        if (text == null || !ReferenceEquals(Message, text)) return;
        Message = null;
        MessageIsError = false;
    }

    internal static void Footer()
    {
        if (Message == null) return;
        if (MessageIsError) ConsoleStyle.FooterWarning(Message);
        else ConsoleStyle.FooterStatus(Message, pending: false);
    }
}
