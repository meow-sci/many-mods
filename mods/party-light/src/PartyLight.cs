using System;
using System.Xml.Serialization;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;

namespace MeowSci.PartyLight;

/// <summary>Per-module simulation state, kept by the game in the part tree's state lists.</summary>
public struct PartyLightState
{
    public bool Lit;
    public Watts Consumed;
}

/// <summary>
/// A light that draws its own power from the vessel's batteries and shines in its own colour.
/// The game knows nothing about this type: <see cref="Hooks"/> adds it to the part XML schema,
/// creates it with the part's other modules, runs it in the power phase and draws its light.
/// </summary>
public sealed class PartyLight : ModuleStateful<PartyLight, PartyLightState, EmptyStruct, EmptyStruct>
{
    /// <summary>
    /// Inside a part's &lt;Components&gt;:
    /// &lt;PartyLight R="255" G="0" B="200"&gt;&lt;Consumed Watts="100" /&gt;&lt;/PartyLight&gt;
    /// </summary>
    [XmlType(TypeName = "PartyLight")]
    public sealed class Template : TemplateDataBase
    {
        [XmlAttribute] public byte R = 255;
        [XmlAttribute] public byte G = 255;
        [XmlAttribute] public byte B = 255;
        [XmlElement] public ConsumedPower Consumed = new();
    }

    /// <summary>&lt;Consumed Watts="100" /&gt;: what the light draws while lit.</summary>
    [XmlType(TypeName = "PartyLightConsumed")]
    public sealed class ConsumedPower
    {
        [XmlAttribute] public float Watts = 100f;
    }

    // Where the light leaves the lamp, in the part's frame: the stock floodlight's lens points along +X.
    private static readonly double3 LensPosition = new(0.338, 0, 0);
    private const float InnerAngle = 0.23f, OuterAngle = 1.57f;

    private float3 _color;
    private float _intensity, _range;
    private Watts _draw;
    private PowerManager _power = null!;

    private PartyLight(string templateId) : base(templateId) { }

    public static void CreateComponents(Part part, PartTemplate template)
    {
        foreach (TemplateDataBase component in template.Components)
        {
            if (component is not Template t) continue;
            float watts = Math.Max(0f, t.Consumed.Watts);
            part.Modules.Add(new PartyLight(t.Key)
            {
                Parent = part,
                _color = new float3(t.R / 255f, t.G / 255f, t.B / 255f),
                // The stock floodlight burns 100 W at intensity 10 over 3 m; scale from there.
                _intensity = watts / 10f,
                _range = 0.3f * MathF.Sqrt(watts),
                _draw = new Watts(watts),
                _power = new PowerManager(part),
            });
        }
    }

    public override void CreateStates(out PartyLightState state, out EmptyStruct fxState)
    {
        state = default;
        fxState = default;
    }

    /// <summary>Each physics step: lit while the batteries on its circuit can pay for it.</summary>
    public static void UpdateModules(ref readonly ModuleUpdateContext context)
    {
        if (!context.Updaters.TryGetOrCreateTypeStateUpdater(out StateUpdater lights)
            || !ModuleStateful<Battery, BatteryState, EmptyStruct, EmptyStruct>.TryGetOrCreateFrom(context.Updaters, out var batteries))
            return;

        var e = lights.GetModulesAndNewStates().GetEnumerator();
        while (e.MoveNext())
        {
            var current = e.Current;
            PartyLight light = current.Module;
            current.State.Lit = light._power.ResourceAvailable(batteries.GetReadOnlyStates());
            current.State.Consumed = Watts.Zero;
            if (!current.State.Lit) continue;
            light._power.Consume(batteries.GetNewStates(), light._draw.Integrate(context.Step.DeltaTime), out Joules used);
            current.State.Consumed = used.Differentiate(context.Step.DeltaTime);
        }
    }

    /// <summary>Each rendered frame: a spot light out of the lens while lit.</summary>
    public void UpdateRenderData(in double4x4 matrixVehicleAsmb2Ego, IViewport viewport)
    {
        PartTree? tree = Parent.Tree;
        if (tree == null || !TryGetFrom(tree.States, out StateList list)
            || (uint)StatesIdx >= (uint)list.States.Length || !list.States[StatesIdx].Lit)
            return;

        double4x4 m = Parent.MatrixAsmb2Ego(in matrixVehicleAsmb2Ego);
        double3 forward = double3.Normalize(new double3(m.M11, m.M12, m.M13));
        Program.LightSystem.CreateLightInstance(
            Light.CreateSpotLight(LensPosition.Transform(m), forward, _range, OuterAngle, InnerAngle, _color, _intensity,
                ELightFlags.CastsShadows | ELightFlags.SoftShadows),
            viewport);
    }

    public override void Dispose() => _power?.Dispose();
}
