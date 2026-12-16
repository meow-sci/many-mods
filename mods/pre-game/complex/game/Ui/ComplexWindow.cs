using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.PreGame.Complex.Drawing;
using MeowSci.PreGame.Complex.Launch;
using MeowSci.PreGame.Complex.Physics;
using MeowSci.Ui;

namespace MeowSci.PreGame.Complex.Ui;

/// <summary>
/// The launch complex's window (Mods > Launch Complex), in the console look of every meow sci window: the places a
/// kitten can visit, each with a Visit button (<see cref="KittenVisits"/>), the platform (roll, the vehicle editor), the
/// dish, and the system's switches. Drawn after the game's interface each frame while open; the harness opens it with <c>complex.window</c>.
/// </summary>
internal static class ComplexWindow
{
    public const string Signature = "MSC-LCX";
    private static readonly ConsoleWindowFit Fit = new() { MinHeightEm = 12f };
    private static readonly string[] VisitButton = ["Visit"];
    private static bool _open;
    private static string? _message;
    private static bool _messageIsError;

    public static bool Open => _open;

    public static void Toggle()
    {
        _open = !_open;
        if (_open) Fit.Request();
    }

    public static void Show(bool open)
    {
        if (open && !_open) Fit.Request();
        _open = open;
    }

    /// <summary>Visits a place as the window's button does; the result is the window's message.</summary>
    public static string Visit(LaunchComplexSystem system, string placeId)
    {
        try
        {
            string result = KittenVisits.Visit(system, placeId);
            _message = result;
            _messageIsError = false;
            return result;
        }
        catch (Exception ex)
        {
            _message = ex.Message;
            _messageIsError = true;
            throw;
        }
    }

    public static void Draw()
    {
        if (!_open || LaunchComplexSystem.Current is not { } system) return;
        bool open = true;
        var (size, condition) = Fit.Next(ConsoleUi.InitialSize(30, 40));
        if (!ConsoleStyle.BeginWindow("pre-game-complex", "LAUNCH COMPLEX", Signature, ref open, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
        {
            _open = open;
            return;
        }
        try
        {
            Fit.MeasureWindow();
            ConsoleStyle.BeginBody("pre-game-complex-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                Body(system);
                Fit.MeasureBody();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            if (ComplexPanels.Message != null) ConsoleStyle.FooterStatus(ComplexPanels.Message, pending: ComplexPanels.MessageIsError);
            else if (_message != null) ConsoleStyle.FooterStatus(_message, pending: _messageIsError);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        _open = open;
    }

    private static readonly string[] ReturnButton = ["Return"];

    private static void CartPanel(LaunchComplexSystem system)
    {
        var carts = system.Scene?.Carts;
        if (carts == null || carts.Count == 0) { ConsoleUi.Hint("No carts in the scene."); return; }
        if (Carts.CartFleet.Problem is { } problem) { ConsoleUi.Hint(problem); return; }
        int out_ = 0, made = 0;
        if (system.TryGetSite(out SiteFrame site))
            foreach (var cart in carts)
                if (Carts.CartFleet.Find(cart) is { } v)
                {
                    made++;
                    if (Carts.CartFleet.TryPlaceOf(system, cart, out var at, out _))
                    {
                        var p = SiteProbe.Position(v, site);
                        if (Math.Sqrt((p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y)) > Carts.CartFleet.BayReach) out_++;
                    }
                }
        ConsoleUi.Hint(made == 0 ? $"{carts.Count} carts are parked once a kitten or craft comes near the site."
            : $"{made} carts, {out_} away from their bays. Get in with the board key or right click > Drive; drive with the rover keys.");
        if (ConsoleUi.ActionRow("Return carts to their bays", "", "carts-return", ReturnButton) == 0)
        {
            Carts.CartFleet.RequestReturn();
            _message = "Carts return to their bays.";
            _messageIsError = false;
        }
        if (system.CartProblem != null) ConsoleUi.Warning(system.CartProblem);
    }

    private static void Body(LaunchComplexSystem system)
    {
        bool site = system.TryGetSite(out _);
        ConsoleUi.Section("Visit", first: true);
        if (!site) ConsoleUi.Hint(system.SiteObstacle);
        else if (system.Scene is not { } scene) ConsoleUi.Hint(system.SceneProblem ?? "No scene.");
        else
        {
            string who = KittenVisits.Visitor ?? "a free kitten of the roster";
            ConsoleUi.Hint($"Sends {who} to a place, standing and in your control.");
            foreach (var place in scene.Places)
                if (ConsoleUi.ActionRow(place.Title, "", "visit-" + place.Id, VisitButton) == 0)
                {
                    try { Visit(system, place.Id); }
                    catch (Exception) { /* the message shows it */ }
                }
        }

        ConsoleUi.Section("Platform");
        if (site)
        {
            ComplexPanels.Platform(system);
            ComplexPanels.Editor(system);
        }

        ConsoleUi.Section("Golf carts");
        if (site) CartPanel(system);

        ConsoleUi.Section("Dish");
        if (site) ComplexPanels.Dish(system);

        ConsoleUi.Section("Options");
        ConsoleUi.CheckboxRow("Launch complex", "complex-site-on", ref ComplexOptions.Site,
            "The whole complex. Off, the game is as it was without it: craft and kittens in the buildings drop to the ground, parked carts go.");
        ConsoleUi.CheckboxRow("Solid", "complex-collide", ref ComplexOptions.Collide,
            "The buildings, pad and paths can be stood on. Off, everything falls through them.");
        if (ConsoleUi.LastReleased && !ComplexOptions.Collide) SiteColliders.Withdraw();
        ConsoleUi.CheckboxRow("Kittens on craft", "complex-kov", ref ComplexOptions.KittensOnVehicles,
            "Kittens stand and walk on craft that stand still.");
        if (system.KittensOnVehiclesProblem != null) ConsoleUi.Warning(system.KittensOnVehiclesProblem);
        if (SitePhysicsPatches.Failures > 0) ConsoleUi.Warning($"Collision failed {SitePhysicsPatches.Failures} times.");
        ConsoleUi.CheckboxRow("VAB in the editor", "complex-editor-room", ref ComplexOptions.EditorRoom,
            "The vehicle editor shows the craft inside our VAB. Off, the game's own room.");
        ConsoleUi.CheckboxRow("VAB at every site", "complex-editor-everywhere", ref ComplexOptions.EditorRoomEverywhere,
            "The VAB also when the editor is opened for the game's own launch sites.");
        if (system.EditorProblem != null) ConsoleUi.Warning(system.EditorProblem);
        if (Editor.VabRoom.Problem != null) ConsoleUi.Warning(Editor.VabRoom.Problem);
        if (system.SaveProblem != null) ConsoleUi.Warning(system.SaveProblem);
        foreach (string line in system.Extensions)
            if (line.Contains(" skipped: ", StringComparison.Ordinal)) ConsoleUi.Warning(line);
    }
}
