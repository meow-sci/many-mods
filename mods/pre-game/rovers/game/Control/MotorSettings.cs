using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The player's two settings on each motor part (docs/rovers/integration.md, "Motor settings"): maximum speed, kept as the
/// motor's turning speed (rad/s), and speed change (m/s per second at the tread). Held per game part; saved as one
/// <c>PreGameMotorSettings</c> element in the part's saved components (designs and games alike), which the game's own XML
/// reader skips when pre-game is missing. Copies and mirrored parts take them along (the part cloner).
/// </summary>
public static class MotorSettings
{
    public const int SchemaNow = 1;
    public const float LeastSpeed = 0.1f, LeastChange = 0.05f, MostChange = 20;

    public sealed class Values
    {
        /// <summary>Motor turning speed, rad/s; NaN for the part's own maximum.</summary>
        public float MaxTurn = float.NaN;

        /// <summary>m/s per second at the tread; NaN for the part's SpeedChange.</summary>
        public float SpeedChange = float.NaN;

        /// <summary>An element of a newer schema read from a save: not used, written back as it came (article 8).</summary>
        public SaveData? Newer;

        public bool IsDefault => float.IsNaN(MaxTurn) && float.IsNaN(SpeedChange) && Newer == null;
    }

    private static readonly ConditionalWeakTable<Part, Values> Table = new();

    /// <summary>Changes on every edit, so rovers recompute their limits.</summary>
    public static int Version { get; private set; }

    public static Values? Of(Part part) => Table.TryGetValue(part, out Values? v) ? v : null;

    public static void Set(Part part, float maxTurn, float speedChange)
    {
        Values v = Table.GetOrCreateValue(part);
        v.Newer = null;   // the player chose: ours from now on
        v.MaxTurn = float.IsFinite(maxTurn) ? maxTurn : float.NaN;
        v.SpeedChange = float.IsFinite(speedChange) ? Math.Clamp(speedChange, LeastChange, MostChange) : float.NaN;
        Version++;
    }

    /// <summary>The settings as saved: an element in the part's saved components.</summary>
    [XmlType("PreGameMotorSettings")]
    public sealed class SaveData : ModuleBase.SaveDataBase
    {
        /// <summary>1 now; 0 (missing) is the first version, written before the number was added, read as 1.</summary>
        [XmlAttribute] public int Schema;
        [XmlAttribute] public float MaxTurn = float.NaN;
        [XmlAttribute] public float SpeedChange = float.NaN;

        public override void OnDataLoad(Mod mod) { }
    }

    internal static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Part), "GetReferenceWithChildren",
                [typeof(uint).MakeByRefType(), typeof(PartInstance), typeof(bool), AccessTools.Inner(typeof(EditorSnapshot), "PreviousTransforms")])
                ?? throw new MissingMethodException("Part.GetReferenceWithChildren"),
            postfix: new HarmonyMethod(typeof(MotorSettings), nameof(Write)));
        harmony.Patch(AccessTools.Method(typeof(PartTree), "ApplyModuleSaveData", [typeof(Part), typeof(List<ModuleBase.SaveDataBase>)])
                ?? throw new MissingMethodException("PartTree.ApplyModuleSaveData"),
            prefix: new HarmonyMethod(typeof(MotorSettings), nameof(Read)));
        harmony.Patch(AccessTools.Method(typeof(PartCloner), "ApplySaveData") ?? throw new MissingMethodException("PartCloner.ApplySaveData"),
            postfix: new HarmonyMethod(typeof(MotorSettings), nameof(Cloned)));
    }

    private static void Write(Part __instance, PartInstance __result)
    {
        WheelSettings.Write(__instance, __result);
        if (Of(__instance) is not { IsDefault: false } v) return;
        __result.Components.Add(v.Newer ?? new SaveData { InstanceOf = "PreGameMotorSettings", Schema = SchemaNow, MaxTurn = v.MaxTurn, SpeedChange = v.SpeedChange });
    }

    // Takes ours out of the list, so the game does not warn that no module took it.
    private static void Read(Part part, ref List<ModuleBase.SaveDataBase> entries)
    {
        if (entries == null) return;
        bool ours = false;
        foreach (ModuleBase.SaveDataBase e in entries)
        {
            if (e is SaveData s)
            {
                ours = true;
                if (s.Schema > SchemaNow) Table.GetOrCreateValue(part).Newer = s;
                else Set(part, s.MaxTurn, s.SpeedChange);
            }
            else if (e is WheelSettings.SaveData wheel)
            {
                ours = true;
                WheelSettings.Read(part, wheel);
            }
        }
        if (ours) entries = entries.Where(x => x is not SaveData and not WheelSettings.SaveData).ToList();
    }

    private static readonly AccessTools.FieldRef<List<Part>> Sources = AccessTools.StaticFieldRefAccess<List<Part>>(AccessTools.Field(typeof(PartCloner), "_sources"));
    private static readonly AccessTools.FieldRef<List<Part>> Clones = AccessTools.StaticFieldRefAccess<List<Part>>(AccessTools.Field(typeof(PartCloner), "_clones"));

    private static void Cloned()
    {
        List<Part> sources = Sources(), clones = Clones();
        for (int i = 0; i < sources.Count && i < clones.Count; i++)
        {
            WheelSettings.Copy(sources[i], clones[i]);
            if (Of(sources[i]) is { IsDefault: false } v)
            {
                Set(clones[i], v.MaxTurn, v.SpeedChange);
                Table.GetOrCreateValue(clones[i]).Newer = v.Newer;
            }
        }
    }
}
