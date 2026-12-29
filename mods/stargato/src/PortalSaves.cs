using System.Text.Json;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace Stargato;

// KSA replaces the save directory when writing. Keep our data beside universe.xml,
// scoped to that exact save, without rewriting the game's XML or saving live leases.
internal static class PortalSaves
{
    private const string FileName = "stargato.json";
    private static readonly JsonSerializerOptions Json = new() { RespectRequiredConstructorParameters = true };
    private sealed record Snapshot(int Version, Pair[] Pairs, Dictionary<string, int> Selections,
        Dictionary<int, float> ChannelSizes);
    private sealed record Pair(int Channel, bool NextSolid, End? Solid, End? Dashed);
    private sealed record End(string Owner, string Body, string? Host, Frame Local, Frame Placed);
    private readonly record struct Vector(double X, double Y, double Z)
    {
        internal Vector(double3 v) : this(v.X, v.Y, v.Z) { }
        internal double3 Value => new(X, Y, Z);
    }

    private sealed record Frame(Vector Center, Vector Normal, Vector Up, double StandOff, float Scale,
        bool Hinged, Vector Support)
    {
        internal static Frame Pack(Gate g) => new(new(g.Center), new(g.Normal), new(g.Up), g.StandOff,
            g.Scale, g.Hinged, new(g.Support));

        internal Gate? Unpack() =>
            Math.Abs(Up.Value.LengthSquared() - 1) < 1e-6 && Math.Abs(Normal.Value.LengthSquared() - 1) < 1e-6 &&
            Math.Abs(double3.Dot(Normal.Value, Up.Value)) < 1e-6 && StandOff is >= 0 and <= 1 && Scale is >= .5f and <= 5 &&
            Support.Value.LengthSquared() <= 1 && double.IsFinite(Center.Value.LengthSquared())
                ? new Gate(Center.Value, Normal.Value, Up.Value, StandOff, Scale, Hinged, Support.Value) : null;
    }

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

    private static End? Capture(Mount? mount, string? owner) => mount == null || owner == null ? null :
        new(owner, mount.Planet.Id, mount.VehicleId, Frame.Pack(mount.Local), Frame.Pack(mount.Placed));

    private static void Write(UncompressedSave __instance, bool __result, bool __runOriginal)
    {
        if (!__result || !__runOriginal || (Mod.Pairs.Count == 0 && Mod.Sizes.Count == 0 && Mod.Selections.Count == 0)) return;
        try
        {
            var pairs = Mod.Pairs.Values.Where(p => p.Solid != null || p.Dashed != null)
                .Select(p => new Pair(p.Channel, p.NextSolid, Capture(p.Solid, p.SolidOwner),
                    Capture(p.Dashed, p.DashedOwner))).ToArray();
            var path = Path.Combine(__instance.Directory.FullName, FileName);
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(new Snapshot(1, pairs, Mod.Selections, Mod.Sizes), Json));
        }
        catch (Exception ex) { Console.WriteLine($"[stargato] Cannot save portals: {ex}"); }
    }

    private static void Load(UncompressedSave __instance, bool __runOriginal)
    {
        if (!__runOriginal || Universe.CurrentSystem is not { } system) return;
        try
        {
            var path = Path.Combine(__instance.Directory.FullName, FileName);
            if (!File.Exists(path)) return;
            if (JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path), Json) is not
                { Version: 1, Pairs: { } pairs, Selections: { } selections, ChannelSizes: { } sizes }) return;

            Mount? Restore(End? end)
            {
                if (end == null || string.IsNullOrWhiteSpace(end.Owner) ||
                    end.Local?.Unpack() is not { } local || end.Placed?.Unpack() is not { } placed) return null;
                foreach (var obj in system.All.AsSpan())
                    if (obj is Celestial body && body.Id == end.Body)
                        return new Mount(body, local, end.Host) { Placed = placed };
                return null;
            }

            foreach (var (owner, id) in selections)
                if (id > 0 && id < ChannelColors.Palette.Length) Mod.Selections[owner] = id;
            foreach (var (id, scale) in sizes)
                if ((uint)id < ChannelColors.Palette.Length) Mod.SetDefaultSize(id, scale);
            foreach (var pair in pairs)
            {
                if (pair == null || (uint)pair.Channel >= ChannelColors.Palette.Length) continue;
                var solid = Restore(pair.Solid);
                var dashed = Restore(pair.Dashed);
                if (solid == null && dashed == null) continue;
                Mod.Pairs.TryAdd(pair.Channel, new PortalPair(pair.Channel)
                {
                    SolidOwner = solid != null ? pair.Solid!.Owner : null,
                    DashedOwner = dashed != null ? pair.Dashed!.Owner : null,
                    Solid = solid, Dashed = dashed, NextSolid = pair.NextSolid
                });
            }
        }
        catch (Exception ex) { Console.WriteLine($"[stargato] Cannot load portals: {ex}"); }
    }
}
