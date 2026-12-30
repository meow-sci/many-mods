using System.Xml.Serialization;
using KSA;

namespace MeowSci.SaveStateTest;

// KSA owns one integer per module in PartTree.States. The template is shared and never edited.
public sealed class ChannelModule : ModuleStateful<ChannelModule, int, EmptyStruct, EmptyStruct>
{
    internal const string TemplateElement = "SaveStateTestChannel";
    internal const string DataElement = "SaveStateTestChannelData";

    [XmlType(TemplateElement)]
    public sealed class Template : TemplateDataBase
    {
        [XmlAttribute("channel")] public int Channel;
    }

    // KSA matches the declaring type and InstanceOf against the live module type and TemplateId.
    [XmlType(DataElement)]
    public sealed class SaveData : SaveDataBase
    {
        [XmlAttribute("channel")] public int Channel;
        public override void OnDataLoad(Mod mod) { }
    }

    private readonly int _initialChannel;

    internal ChannelModule(Template template) : base(template.Key)
        => _initialChannel = Math.Clamp(template.Channel, 0, 9);

    public override void CreateStates(out int state, out EmptyStruct fxState)
    {
        state = _initialChannel;
        fxState = default;
    }

    public override SaveDataBase? GetSaveData(ref uint localRunningId, ModuleStateList states)
        => TryGetFrom(states, out var list) ? new SaveData
        {
            InstanceOf = TemplateId,
            LocalInstanceId = localRunningId++,
            Channel = list.GetState(this)
        } : null;

    public override void ApplySaveData(SaveDataBase saveData, ModuleStateList states)
    {
        if (TryGetFrom(states, out var list))
            list.GetModuleAndAllMutableStatesForInitialization(this).State =
                Math.Clamp(((SaveData)saveData).Channel, 0, 9);
    }

    internal int Channel => Parent.Tree is { } tree && TryGetFrom(tree.States, out var list)
        ? list.GetState(this) : throw new InvalidOperationException("Channel state is unavailable.");

    internal void Select(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 9);
        var tree = Parent.Tree;
        if (tree == null || !TryGetFrom(tree.States, out var list) || list.GetState(this) == value) return;

        bool editing = InEditor(Parent);
        if (editing) VehicleEditor.SyncHistoryBeforeEditFor(tree);
        using var update = new StateUpdater(list);
        update.GetNewState(this) = value;
        update.UpdateBulkStates();
        if (editing)
        {
            tree.HasUnsavedChanges = true;
            VehicleEditor.MarkHistoryStepFor(tree, EditorHistoryAction.PartSettings);
        }
    }

    internal static bool InEditor(Part part) => Program.Editor is { } editor && part.Tree is { } tree
        && (tree == editor.EditingSpace.Parts || editor.UnattachedPartTrees.Contains(tree));
}
