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
    private sealed record Item(string Owner, string Body, double[]? Pink, double[]? Yellow, bool NextPink,
        string? YellowBody = null, string? PinkHost = null, string? YellowHost = null,
        int Channel = 0, string? SecondOwner = null, double[]? PinkPlaced = null, double[]? YellowPlaced = null);
    private sealed record Snapshot(int Version, Item[] Pairs, Dictionary<string, float>? Sizes,
        Dictionary<string, int>? Selections = null, Dictionary<int, float>? ChannelSizes = null);

    // Keep retired channel records on disk without leasing cameras or enabling traversal.
    private static readonly List<Item> Inactive = [];
    internal static void Reset() => Inactive.Clear();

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
        g.Normal.X, g.Normal.Y, g.Normal.Z, g.Up.X, g.Up.Y, g.Up.Z, g.StandOff, g.Hinged ? 1 : 0, g.Scale,
        g.Support.X, g.Support.Y, g.Support.Z];

    private static Gate? Unpack(double[]? data)
    {
        if (data is not { Length: 10 or 11 or 15 } || !data.All(double.IsFinite)) return null;
        bool legacy = data.Length < 15;
        var normal = new double3(data[3], data[4], data[5]);
        var g = new Gate(new(data[0], data[1], data[2]), normal, new(data[6], data[7], data[8]), data[9],
            legacy ? 1 : (float)data[11], legacy ? data[9] == 0 : data[10] == 1,
            legacy ? normal * data[9] : new double3(data[12], data[13], data[14]));
        return Math.Abs(g.Up.LengthSquared() - 1) < 1e-6 && Math.Abs(g.Normal.LengthSquared() - 1) < 1e-6 &&
            Math.Abs(double3.Dot(g.Normal, g.Up)) < 1e-6 && g.StandOff is >= 0 and <= 1 && g.Scale is >= .5f and <= 5 &&
            g.Support.LengthSquared() <= 1 && double.IsFinite(g.Center.LengthSquared()) ? g : null;
    }

    private static void Write(UncompressedSave __instance, bool __result, bool __runOriginal)
    {
        if (!__result || !__runOriginal || (Mod.Pairs.Count == 0 && Mod.Sizes.Count == 0 && Mod.Selections.Count == 0 && Inactive.Count == 0)) return;
        try
        {
            static double[]? Origin(Mount? mount) =>
                mount != null && mount.Local != mount.Placed ? Pack(mount.Placed) : null;
            var pairs = new List<Item>(Inactive);
            foreach (var pair in Mod.Pairs.Values)
                if ((pair.Pink ?? pair.Yellow) is { } anchor)
                    pairs.Add(new(pair.PinkOwner ?? pair.YellowOwner!, anchor.Planet.Id, pair.Pink is { } first ? Pack(first.Local) : null,
                        pair.Yellow is { } second ? Pack(second.Local) : null, pair.NextPink, pair.Yellow?.Planet.Id,
                        pair.Pink?.VehicleId, pair.Yellow?.VehicleId, pair.Channel, pair.YellowOwner,
                        Origin(pair.Pink), Origin(pair.Yellow)));
            var path = Path.Combine(__instance.Directory.FullName, FileName);
            File.WriteAllText(path, JsonSerializer.Serialize(new Snapshot(5, pairs.ToArray(), null, Mod.Selections, Mod.Sizes)));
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
            if (JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) is not { Version: 1 or 2 or 3 or 4 or 5, Pairs: { } pairs } save) return;
            if (save.Selections != null)
                foreach (var (owner, id) in save.Selections)
                    if (id > 0 && id < ChannelColors.Palette.Length) Mod.Selections[owner] = id;
            if (save.ChannelSizes != null)
                foreach (var (id, scale) in save.ChannelSizes)
                    if ((uint)id < ChannelColors.Palette.Length) Mod.SetDefaultSize(id, scale);
            foreach (var item in pairs)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Owner)) continue;
                var pink = Unpack(item.Pink);
                if (pink == null && (item.Pink != null || item.Yellow == null)) continue;
                var yellow = Unpack(item.Yellow);
                if (item.Yellow != null && yellow == null) continue;
                Celestial? a = null, b = null;
                foreach (var obj in system.All.AsSpan())
                    if (obj is Celestial body)
                    {
                        if (body.Id == item.Body) a = body;
                        if (body.Id == (item.YellowBody ?? item.Body)) b = body;
                    }
                if (a == null || b == null) continue;
                // Old saves had one independent pair per owner. Give each its
                // own channel instead of overwriting the first pair on channel 0.
                int id = save.Version < 3 ? Mod.Pairs.Count + Inactive.Count : item.Channel;
                if (id < 0) continue;
                if (id >= ChannelColors.Palette.Length)
                {
                    Inactive.Add(item with { Channel = id });
                    continue;
                }
                if (save.Version < 3)
                {
                    Mod.Selections[item.Owner] = id;
                    if (save.Sizes?.TryGetValue(item.Owner, out var scale) == true) Mod.SetDefaultSize(id, scale);
                }
                if (save.Version < 4)
                {
                    pink = pink?.Resize(Mod.SizeFor(id));
                    yellow = yellow?.Resize(Mod.SizeFor(id));
                }
                if (save.Version < 5)
                {
                    // Keep standing gates on the original sill as their default height increases.
                    static Gate? Raise(Gate? g) => g is { Hinged: true } gate
                        ? gate.Move(0, (Gate.HalfHeight - .85) * gate.Scale) : g;
                    pink = Raise(pink);
                    yellow = Raise(yellow);
                }
                Mod.Pairs.TryAdd(id, new PortalPair(id)
                {
                    PinkOwner = pink.HasValue ? item.Owner : null,
                    YellowOwner = yellow.HasValue ? item.SecondOwner ?? item.Owner : null,
                    Pink = pink is { } p ? new(a, p, item.PinkHost) { Placed = Unpack(item.PinkPlaced) ?? p } : null,
                    Yellow = yellow is { } g ? new(b, g, item.YellowHost) { Placed = Unpack(item.YellowPlaced) ?? g } : null,
                    NextPink = item.NextPink
                });
            }
        }
        catch (Exception ex) { Console.WriteLine($"[foldpaw] Cannot load portals: {ex}"); }
    }
}
