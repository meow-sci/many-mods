using System.Xml.Serialization;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.Lifeline;

// A directed edge lives on its source vehicle's root in universe.xml.
// Blueprint exports have no second vessel, so never receive live edges.
[XmlType("OutOfOptionsLifeline")]
public sealed class TetherData : ModuleBase.SaveDataBase
{
    [XmlAttribute] public string To = "";
    [XmlAttribute] public uint FromPart;
    [XmlAttribute] public uint ToPart;
    [XmlAttribute] public float Slide;
    [XmlAttribute] public float FromSlide;
    [XmlAttribute] public float Length;
    [XmlAttribute] public float Target;
    [XmlAttribute] public float Progress;
    [XmlAttribute] public float Extra;
    [XmlAttribute] public bool Waiting;

    public TetherData() => InstanceOf = "ooo-lifeline";
    public override void OnDataLoad(KSA.Mod mod) { }

    internal bool Sane => To.Length != 0 && Length > 0 && float.IsFinite(Length) &&
        Target > 0 && float.IsFinite(Target) && float.IsFinite(Slide) && float.IsFinite(FromSlide) &&
        Progress is >= 0 and <= 1 && Extra is >= 0 and <= 5;
}

public static class TetherSaves
{
    public static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(XmlHelper),nameof(XmlHelper.BuildAttributeOverrides)),
            postfix:new HarmonyMethod(typeof(TetherSaves),nameof(Register)));
        Register(XmlHelper.AttributeOverrides);
    }

    // Extend both the existing mapping and fresh mappings built by other mods.
    internal static void Register(XmlAttributeOverrides __result)
    {
        var list = __result[typeof(PartInstance),nameof(PartInstance.Components)]!.XmlElements;
        foreach (XmlElementAttribute item in list) if (item.Type == typeof(TetherData)) return;
        list.Add(new XmlElementAttribute("OutOfOptionsLifeline",typeof(TetherData)));
    }

    // Match stock ladder attachment saving. Local IDs are per tree and are
    // regenerated on every save. An EVA uses its backpack root as its endpoint.
    private static uint? LocalId(PartInstance root,Part part)
    {
        var tree = new PartInstanceTreeIterator(root);
        while (tree.GetNextNode() is { } node)
            if (node.GlobalInstanceId == part.InstanceId) return node.LocalInstanceId;
        return null;
    }

    [HarmonyPatch(typeof(CelestialSystem),nameof(CelestialSystem.SerializeSave))]
    private static class Save
    {
        static void Postfix(CelestialSystemData __result)
        {
            foreach (var line in Lifelines.Lines)
            {
                if (!line.Source.Valid || !line.Anchor.Valid) continue;
                var from = line.Source.Ship;
                var to = line.Anchor.Ship;
                if (__result.Vehicles.Find(v => v.Id == from.Id)?.RootPartInstance is not { } a ||
                    __result.Vehicles.Find(v => v.Id == to.Id)?.RootPartInstance is not { } b ||
                    LocalId(a,line.Source.Rail ?? from.Parts.Root) is not { } start ||
                    LocalId(b,line.Anchor.Rail ?? to.Parts.Root) is not { } end) continue;
                a.Components.Add(new TetherData {
                    FromPart = start, To = to.Id, ToPart = end, Slide = line.Slide, FromSlide = line.FromSlide,
                    Length = line.Length, Target = line.Target, Progress = line.Progress,
                    Waiting = line.Waiting, Extra = line.Extra
                });
            }
        }
    }

    private static Part? Resolve(Vehicle ship,PartInstance root,uint id)
    {
        var live = new PartTreeIterator(ship.Parts.Root);
        var saved = new PartInstanceTreeIterator(root);
        while (live.GetNextNode() is { } part && saved.GetNextNode() is { } node)
            if (node.LocalInstanceId == id && node.InstanceOf == part.Template.Id) return part;
        return null;
    }

    private static void Restore(CelestialSystem world,CelestialSystemData system,VehicleData owner,TetherData data)
    {
        if (!data.Sane || owner.Id == data.To ||
            world.Get(owner.Id) is not Vehicle a || world.Get(data.To) is not Vehicle b ||
            system.Vehicles.Find(v => v.Id == data.To)?.RootPartInstance is not { } root ||
            Resolve(a,owner.RootPartInstance!,data.FromPart) is not { } start ||
            Resolve(b,root,data.ToPart) is not { } end) return;

        var source = new Source(a,a is KittenEva ? null : start);
        var anchor = new Anchor(b,b is KittenEva ? null : end);
        if (!source.Valid || !anchor.Valid || Lifelines.Connected(source,anchor) ||
            (source.IsSpool && Lifelines.Used(source) != 0) ||
            (a is KittenEva && (start != a.Parts.Root || Lifelines.Used(source) >= Lifelines.Capacity)) ||
            (b is KittenEva ? !source.IsSpool || end != b.Parts.Root || Lifelines.Used(new Source(b)) >= Lifelines.Capacity
                            : !Anchor.IsRail(end))) return;

        float travel = new Anchor(a,source.Rail).Travel;
        var line = new Line(source,anchor,data.Length) {
            FromSlide = Math.Clamp(data.FromSlide,-travel,travel),
            Slide = Math.Clamp(data.Slide,-anchor.Travel,anchor.Travel),
            Progress = data.Progress, Extra = data.Extra, Target = data.Target,
            Waiting = data.Waiting && source.IsSpool,
            MaxPaid = source.IsSpool ? Math.Max(Lifelines.MaxLength,Math.Max(data.Length,data.Target)) : Lifelines.MaxLength
        };
        // No new reach/visibility gate. A queued shot resumes at launch on
        // the next dispatch. Rebuild the curve even if the game loads paused.
        if (!line.Waiting)
        {
            var delta = float3.Pack(line.Delta);
            if (!float.IsFinite(delta.Length())) return;
            if (line.Latched)
            {
                line.Scene.Gather(source,anchor,line.Point,Math.Max(line.Length,delta.Length()));
                line.Cable.Step(delta,line.Length,0,line.Scene,Lifelines.Rigidity);
                line.TakeUp(line.Cable.Route.Distance,delta.Length(),0);
                line.Scene.Reset();
            }
            else line.Cable.Step(delta,line.Length,0);
        }
        Lifelines.Lines.Add(line);
    }

    [HarmonyPatch(typeof(CelestialSystem),nameof(CelestialSystem.DeserializeSave))]
    private static class Load
    {
        // Consume only our records before stock module replay. Resolve after
        // every craft exists, independent of the order of vehicles in the XML.
        static void Prefix(CelestialSystemData system,out List<(VehicleData Owner,TetherData Data)> __state)
        {
            Lifelines.Clear();
            __state = [];
            foreach (var vehicle in system.Vehicles)
            {
                if (vehicle.RootPartInstance is not { } root) continue;
                foreach (var component in root.Components)
                    if (component is TetherData data) __state.Add((vehicle,data));
                root.Components.RemoveAll(static c => c is TetherData);
            }
        }

        static void Postfix(CelestialSystem __instance,CelestialSystemData system,List<(VehicleData Owner,TetherData Data)> __state)
        {
            foreach (var (owner,data) in __state)
            {
                owner.RootPartInstance!.Components.Add(data);
                try { Restore(__instance,system,owner,data); }
                catch (Exception ex) { Console.WriteLine($"Lifeline skipped {owner.Id} to {data.To}: {ex.Message}"); }
            }
        }
    }
}
