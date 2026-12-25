using System.Text.Json;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace Foldpaw;

// KSA replaces the save directory when writing. Keep our data beside universe.xml,
// scoped to that exact save, without rewriting the game's XML or saving live leases.
internal static class PortalSaves
{
    private const string FileName = "foldpaw.json";
    private sealed record Item(string Owner, string Body, double[] Pink, double[]? Yellow, bool NextPink);
    private sealed record Snapshot(int Version, Item[] Pairs, Dictionary<string, float>? Sizes);

    internal static void Install(Harmony hooks)
    {
        void After(Type type, string name, Type[] parameters, string handler) =>
            hooks.Patch(AccessTools.Method(type, name, parameters), postfix: new HarmonyMethod(typeof(PortalSaves), handler));

        After(typeof(UncompressedSave), nameof(UncompressedSave.Write), [], nameof(Write));
        After(typeof(UncompressedSave), "ApplyLoaded", [], nameof(Load));
        After(typeof(Universe), nameof(Universe.CreateSystem), [typeof(string)], nameof(Replaced));
        After(typeof(Universe), nameof(Universe.DeserializeSave), [typeof(UniverseData)], nameof(Replaced));
    }

    private static void Replaced(bool __runOriginal)
    {
        if (__runOriginal) Mod.ChangeWorld();
    }

    private static double[] Pack(Gate g) => [g.Center.X, g.Center.Y, g.Center.Z,
        g.Normal.X, g.Normal.Y, g.Normal.Z, g.Up.X, g.Up.Y, g.Up.Z, g.StandOff, g.Ceiling ? 1 : 0];

    private static Gate? Unpack(double[]? data)
    {
        if (data is not { Length: 10 or 11 } || !data.All(double.IsFinite)) return null;
        var g = new Gate(new(data[0], data[1], data[2]), new(data[3], data[4], data[5]),
            new(data[6], data[7], data[8]), data[9], data.Length == 11 && data[10] == 1);
        return Math.Abs(g.Up.LengthSquared() - 1) < 1e-6 && Math.Abs(g.Normal.LengthSquared() - 1) < 1e-6 &&
            Math.Abs(double3.Dot(g.Normal, g.Up)) < 1e-6 && g.StandOff is >= 0 and <= 1 &&
            double.IsFinite(g.Center.LengthSquared()) ? g : null;
    }

    private static void Write(UncompressedSave __instance, bool __result, bool __runOriginal)
    {
        if (!__result || !__runOriginal || (Mod.Pairs.Count == 0 && Mod.Sizes.Count == 0)) return;
        try
        {
            var pairs = new List<Item>();
            foreach (var pair in Mod.Pairs.Values)
                if (pair.Pink is { } first)
                    pairs.Add(new(pair.OwnerId, pair.Body.Id, Pack(first), pair.Yellow is { } second ? Pack(second) : null, pair.NextPink));
            var path = Path.Combine(__instance.Directory.FullName, FileName);
            File.WriteAllText(path, JsonSerializer.Serialize(new Snapshot(1, pairs.ToArray(), Mod.Sizes)));
        }
        catch (Exception ex) { Console.WriteLine($"[foldpaw] Cannot save portals: {ex}"); }
    }

    private static void Load(UncompressedSave __instance, bool __runOriginal)
    {
        if (!__runOriginal || Universe.CurrentSystem is not { } system) return;
        try
        {
            var path = Path.Combine(__instance.Directory.FullName, FileName);
            if (!File.Exists(path)) return;
            if (JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) is not { Version: 1, Pairs: { } pairs } save) return;
            if (save.Sizes != null)
                foreach (var (owner, scale) in save.Sizes) Mod.Resize(owner, scale);
            foreach (var item in pairs)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Owner) || Unpack(item.Pink) is not { } pink) continue;
                var yellow = Unpack(item.Yellow);
                if (item.Yellow != null && yellow == null) continue;
                foreach (var obj in system.All.AsSpan())
                    if (obj is Celestial body && body.Id == item.Body)
                    {
                        Mod.Pairs.TryAdd(item.Owner, new PortalPair(item.Owner, body)
                            { Pink = pink, Yellow = yellow, NextPink = item.NextPink });
                        break;
                    }
            }
        }
        catch (Exception ex) { Console.WriteLine($"[foldpaw] Cannot load portals: {ex}"); }
    }
}
