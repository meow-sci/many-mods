using System.Text.Json;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.MagicLegs.Physics;
using MeowSci.Ui;
using StarMap.API;
using Menu = MeowSci.ModsMenu.ModsMenu;

namespace MeowSci.MagicLegs;

[StarMapMod]
public sealed class Mod
{
    private readonly Harmony _patches = new("MeowSci.MagicLegs");
    internal static bool HudEnabled = true;
    internal static float2 SettingsPoint, HudPoint;

    private static void MenuEntries()
    {
        if (ImGui.MenuItem("Settings"u8)) Open = !Open;
        var offset = ImGui.GetMainViewport().Pos;
        SettingsPoint = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - offset;
        if (ImGui.MenuItem("Suspension HUD"u8, default(ImString), HudEnabled)) HudEnabled = !HudEnabled;
        HudPoint = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f - offset;
    }
    private static PartTemplate? _template;
    private static double _original;
    private static Settings _requested = new();
    internal static Settings Tuning { get; private set; } = new();
    internal static string? Error;
    internal static bool Ready, Open;
    internal static long Frames;
    public bool ImmediateUnload => false;

    [StarMapAllModsLoaded]
    public void Start()
    {
        try
        {
            _template = ModLibrary.Get<PartTemplate>(Gear.Stock);
            _original = _template.CrashTolerance;
            _patches.PatchAll(typeof(Mod).Assembly);
            Menu.Install(_patches, "Magic Legs", MenuEntries, Fault);
            Ready = true;
        }
        catch (Exception ex)
        {
            Menu.Uninstall();
            _patches.UnpatchAll(_patches.Id);
            Fault(ex);
        }
    }

    internal static void Fault(Exception ex)
    {
        if (Interlocked.CompareExchange(ref Error, ex.ToString(), null) == null)
            Console.WriteLine($"magic-legs: {ex}");
    }

    // Only change the template and worker snapshot while the vehicle workers are joined.
    internal static void Publish()
    {
        if (_requested == Tuning || _template == null) return;
        _template.CrashTolerance = _requested.CrashMPa * 1e6;
        Tuning = _requested;
        Gear.WakeLander();
    }

    [StarMapAfterGui]
    public void Draw(double dt)
    {
        Menu.EndFrame();
        if (!Open) return;
        ConsoleUi.PlaceFirstUse(.99f, .5f, new float2(1f, .5f));
        if (!ConsoleStyle.BeginWindow("magic-legs", "MAGIC LEGS", "MSC-LEG", ref Open,
            ConsoleUi.InitialSize(31, 34), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) return;
        try
        {
            Frames++;
            ConsoleStyle.BeginBody("magic-legs-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                Controls();
                ConsoleUi.Section("Deployed legs");
                Gear.Readouts();
            }
            finally { ConsoleStyle.PopWidgetStyle(); ConsoleStyle.EndBody(); }
            ConsoleStyle.BeginFooter();
            if (Error != null) ConsoleStyle.FooterWarning("Suspension fault. Check the log.");
            else ConsoleStyle.FooterStatus("All vessels  /  This session", false);
            ConsoleStyle.EndFooter();
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    private static void Controls()
    {
        Settings s = _requested;
        ConsoleUi.Section("Suspension", first: true);
        float travel = s.TravelM, gas = s.GasForceN / 1000, bump = s.CompressionNsPerM / 1000,
            rebound = s.ReboundNsPerM / 1000, grip = s.Friction, strength = s.CrashMPa;
        bool changed = ConsoleUi.SliderRow("Travel", "ml-travel", ref travel, .1f, .85f, 2, "m", "Maximum piston stroke. Shortening a loaded leg can cause a hard stop.");
        changed |= ConsoleUi.SliderRow("Spring", "ml-spring", ref gas, 5, 100, 1, "kN", "Gas spring force scale. Increase to reduce sag on heavier craft.");
        changed |= ConsoleUi.SliderRow("Compression", "ml-bump", ref bump, 0, 60, 1, "kNs/m", "Resistance while shortening. Too much can overload the first leg down.");
        changed |= ConsoleUi.SliderRow("Rebound", "ml-return", ref rebound, 0, 80, 1, "kNs/m", "Resistance while extending. Increase to reduce bounce.");
        changed |= ConsoleUi.SliderRow("Grip", "ml-grip", ref grip, 0, 1.5f, 2, "", "Foot friction coefficient. Lower values allow more sliding.");
        changed |= ConsoleUi.SliderRow("Crash limit", "ml-limit", ref strength, 10, 150, 1, "MPa", "The stock part's pressure limit. Applies to strut stress and rigid collisions.");
        float fraction = s.SweptFraction, exponent = s.GasExponent, oil = s.OrificeNs2PerM2 / 1000,
            relief = s.ReliefN / 1000, area = s.LoadAreaM2 * 1e4f;
        if (ConsoleUi.Fold("Strut details", "ml-advanced"))
        {
            changed |= ConsoleUi.SliderRow("Gas volume used", "ml-sweep", ref fraction, .1f, .9f, 2, "", "Fraction displaced at full stroke. Higher values stiffen the end of travel.");
            changed |= ConsoleUi.SliderRow("Gas exponent", "ml-power", ref exponent, 1, 1.67f);
            changed |= ConsoleUi.SliderRow("Oil drag", "ml-oil", ref oil, 0, 20, 1, "kN", "Quadratic damping force at 1 m/s.");
            changed |= ConsoleUi.SliderRow("Relief valve", "ml-relief", ref relief, 10, 250, 0, "kN", "Maximum force from the hydraulic damper alone.");
            changed |= ConsoleUi.SliderRow("Load area", "ml-area", ref area, 5, 100, 1, "cm2", "Effective structural section carrying the load at standard scale.");
        }
        if (changed) Request(s with { TravelM = travel, GasForceN = gas * 1000, CompressionNsPerM = bump * 1000,
            ReboundNsPerM = rebound * 1000, Friction = grip, CrashMPa = strength, SweptFraction = fraction,
            GasExponent = exponent, OrificeNs2PerM2 = oil * 1000, ReliefN = relief * 1000, LoadAreaM2 = area / 1e4f });
        ConsoleUi.Readout("Rated load", $"{_requested.CrashMPa * _requested.LoadAreaM2 * 1000:F1} kN per leg", "At standard scale. A rigid impact can still break a leg.");
        if (ConsoleUi.Button("Restore defaults", ConsoleUi.FullWidth, id: "ml-reset")) Request(new());
    }

    private static void Request(Settings settings)
    {
        if (settings.Valid) _requested = settings;
    }

    [AgentCommand("legs.window", Summary = "Show the Magic Legs console, restore defaults or set slider values.",
        Params = ["open:bool", "reset:bool", "springKN:number", "crashMPa:number"])]
    internal static string Window(string parameters)
    {
        using var input = JsonDocument.Parse(parameters);
        var p = input.RootElement;
        if (p.TryGetProperty("open", out var open)) Open = open.GetBoolean();
        if (p.TryGetProperty("reset", out var reset) && reset.GetBoolean()) Request(new());
        if (p.TryGetProperty("springKN", out var spring)) Request(_requested with { GasForceN = Math.Clamp(spring.GetSingle(), 5, 100) * 1000 });
        if (p.TryGetProperty("crashMPa", out var limit)) Request(_requested with { CrashMPa = Math.Clamp(limit.GetSingle(), 10, 150) });
        return Gear.Status(parameters);
    }

    [StarMapUnload]
    public void Unload()
    {
        Menu.Uninstall();
        Ready = Open = false;
        _patches.UnpatchAll(_patches.Id);
        if (_template != null && Tuning != new Settings()) _template.CrashTolerance = _original;
        Gear.Reset();
    }
}
