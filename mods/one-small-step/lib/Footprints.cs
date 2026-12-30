using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using KSA;
using MeowSci.SurfaceMarks;

namespace MeowSci.OneSmallStepLib;

public static partial class Footprints
{
    public const int Default = Trail.Default, Max = Trail.Max;
    public static bool Enabled => MarkLayer.Enabled;
    public static int Limit => MarkLayer.Limit;
    public static int SaveLimit => MarkLayer.SaveLimit;
    public static int Count => MarkLayer.Count;
    public static string? Problem => MarkLayer.Problem;
    public static void Clear() => MarkLayer.Clear();
    public static void Stop() => MarkLayer.Stop();
    public const int DefaultFullPercent = Impressions.DefaultFullPercent;
    public static int FullPercent { get; private set; }
    private sealed record Settings(int Retain = Default, int Save = Default, int FullPercent = DefaultFullPercent);
    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "one-small-step", "settings.json");

    public static void Start()
    {
        Settings settings = new();
        try
        {
            if (File.Exists(SettingsPath)) settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? settings;
        }
        catch (Exception ex) { MarkLayer.Log("settings", ex); }
        Configure(settings.Retain, settings.Save, settings.FullPercent, false);
        MarkLayer.Start(Reset, tile => _previousTile = tile);
        try
        {
            MarkLayer.Patches.Patch(AccessTools.DeclaredMethod(typeof(KittenEva), nameof(KittenEva.UpdateRenderData)),
                postfix: new HarmonyMethod(typeof(Footprints),nameof(AfterPose)));
        }
        catch (Exception ex) { MarkLayer.Fault(ex); }
    }

    private static void Reset()
    {
        _previousTile = _lastScuff = 0;
        _scuffs = _landings = _left = _right = _rejected = 0;
        _downward = _sideways = 0;
        Walkers.Clear();
    }

    public static void Configure(int retain, int save, int fullPercent, bool persist)
    {
        FullPercent = Math.Clamp(fullPercent,0,100);
        MarkLayer.Configure(retain,save);
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(Limit,SaveLimit,FullPercent)));
        }
        catch (Exception ex) { MarkLayer.Log("settings not saved", ex); }
    }

    public static JsonObject State()
    {
        var state = MarkLayer.State();
        state["scuffs"] = _scuffs;
        state["scuffTile"] = _lastScuff;
        state["scuffLayout"] = Print.LayoutOf(_lastScuff);
        state["impactSpeed"] = _downward;
        state["slideSpeed"] = _sideways;
        state["landings"] = _landings;
        state["left"] = _left;
        state["right"] = _right;
        state["rejected"] = _rejected;
        state["fullPercent"] = FullPercent;
        return state;
    }
}
