using System.Xml;
using System.Xml.Serialization;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Launch defaults for one OutOfOptionsCore, including cores supplied by other packs.
/// KSA owns the state, its editor history, and its design and game serialization.</summary>
public sealed class RoverCoreModule : ModuleStateful<RoverCoreModule, RoverControls, EmptyStruct, EmptyStruct>
{
    internal const string Element = "OutOfOptionsRoverDefaults";
    private const string Schema = "1";

    // KSA matches the declaring type plus InstanceOf to the module and its TemplateId.
    [XmlType(Element)]
    public sealed class SaveData : SaveDataBase
    {
        [XmlAttribute] public string Schema = RoverCoreModule.Schema;
        public RoverControlsXml? Controls;
        [XmlAnyAttribute] public XmlAttribute[]? ExtraAttributes;
        [XmlAnyElement] public XmlElement[]? ExtraElements;
        public override void OnDataLoad(Mod mod) { }
    }

    private SaveData? _unknown;
    internal bool ReadOnly => _unknown != null;

    private RoverCoreModule() : base(Element) { }

    internal static void Create(Part part, PartTemplate template)
    {
        foreach (var item in template.Components)
            if (item is OutOfOptionsCore)
            {
                part.Modules.Add(new RoverCoreModule { Parent = part });
                break;
            }
    }

    internal static RoverCoreModule? Find(Part part)
    {
        foreach (var module in part.Modules.Get<RoverCoreModule>()) return module;
        return null;
    }

    public override void CreateStates(out RoverControls state, out EmptyStruct fxState)
    {
        state = RoverControls.Default;
        fxState = default;
    }

    public override SaveDataBase? GetSaveData(ref uint localRunningId, ModuleStateList states)
    {
        if (!TryGetFrom(states, out var list)) return null;
        var controls = list.GetState(this);
        if (_unknown == null && controls == RoverControls.Default) return null;
        return new SaveData
        {
            InstanceOf = TemplateId, LocalInstanceId = localRunningId++,
            Schema = _unknown?.Schema ?? Schema,
            Controls = _unknown == null ? RoverControlsXml.From(controls) : _unknown.Controls,
            ExtraAttributes = _unknown?.ExtraAttributes, ExtraElements = _unknown?.ExtraElements,
        };
    }

    public override void ApplySaveData(SaveDataBase saveData, ModuleStateList states)
    {
        if (saveData is not SaveData data || !TryGetFrom(states, out var list)) return;
        _unknown = data.Schema == Schema ? null : data;
        list.GetModuleAndAllMutableStatesForInitialization(this).State =
            _unknown == null && data.Controls != null ? data.Controls.Read() : RoverControls.Default;
    }

    internal RoverControls Defaults => Parent.Tree is { } tree && TryGetFrom(tree.States, out var list)
        ? list.GetState(this) : RoverControls.Default;

    internal void Edit(RoverControls controls, bool dragging = false)
    {
        if (ReadOnly || Parent.Tree is not { } tree || !TryGetFrom(tree.States, out var list)
            || controls == list.GetState(this)) return;
        if (!dragging) VehicleEditor.SyncHistoryBeforeEditFor(tree);
        using (var update = new StateUpdater(list))
        {
            update.GetNewState(this) = controls;
            update.UpdateBulkStates();
        }
        tree.HasUnsavedChanges = true;
        if (!dragging) VehicleEditor.MarkHistoryStepFor(tree, EditorHistoryAction.PartSettings);
    }
}
