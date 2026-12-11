using System;
using System.Xml.Serialization;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Native module-save envelope for a kitten's Spacecat Spiff nodes (the v1 anchor payload) and its saved mode.
/// Saves refer to the save key, the XML element name and the payload marker: never rename them (docs/saves.md).
/// </summary>
public sealed class SpiffAnchorModule : Module<SpiffAnchorModule>, IDisposable
{
    public const string SaveKey = "spacecat-spiff.anchors";
    public const string ElementName = "SpacecatSpiffAnchors";

    [XmlType(ElementName)]
    public sealed class SaveData : ModuleBase.SaveDataBase
    {
        [XmlAttribute]
        public string Payload = "";

        /// <summary>Spacecat Spiff mode at save time (<see cref="SpiffModeRecord"/> JSON), or empty for EVA.</summary>
        [XmlAttribute]
        public string Mode = "";

        public SaveData() => InstanceOf = SaveKey;
        public override void OnDataLoad(KSA.Mod mod) { }
    }

    public SpiffAnchorModule() : base(SaveKey) { }

    // The constructor patch must restore connectors before native index reconnection. This module
    // claims that already-applied record so native module replay does not report it as dropped.
    public override void ApplySaveData(ModuleBase.SaveDataBase saveData, ModuleStateList states) { }
    public override void Dispose() { }
}
