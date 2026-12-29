---
type: Concept
description: How a mod-defined KSA stateful module survives design and game reloads.
---
# How the channel reaches disk

`assets/SaveStateTest.xml` extends a new child of the small probe core. Other parts can opt in by adding this element under Components with a unique key.

```xml
<SaveStateTestChannel Key="Channel" channel="0" />
```

KSA only scans its own assembly for XML types. At StarMap BeforeMain, `ModEntry.Register` adds a template item to PartTemplate.Components and a save element to PartInstance.Components. It covers fresh attribute maps and the existing shared map. KSA's stock factory explicitly lists its module classes, so a postfix on ModuleList.CreateModules builds one ChannelModule per matching template before the part finishes construction.

`ChannelModule` derives from `ModuleStateful<ChannelModule, int, EmptyStruct, EmptyStruct>`. CreateStates reads the template default. Select writes through KSA's StateUpdater, recording an editor history step and marking the design dirty when appropriate. There is no other live channel store. Numeric XML inputs are clamped to 0–9.

KSA calls the module's GetSaveData and ApplySaveData overrides. Nesting SaveData in ChannelModule is important. ModuleList matches its declaring type and InstanceOf to the module type and TemplateId. The game assigns local IDs via the counter passed to GetSaveData. The result for a root probe in a real game save was

```xml
<SaveStateTestChannelData InstanceOf="Channel" LocalInstanceId="5" channel="7" />
```

## Menu placement

The native module OnDrawUi callback runs before the flight popup opens. KSA draws the stock controls explicitly. Two Harmony postfixes append a two-column ImGui row inside the open UI.

- Part.DrawPartInfo finishes both the editor details and pinned flight window.
- Part.ShowContextMenu finishes the ordinary flight popup. Skip if it requests closure or IsPartWindowOpen is true, since pinned details also call DrawPartInfo.

These points follow all stock rows in build 6121. Another mod may append controls later.

## Limits

Use a fresh process. A serializer constructed by another mod before registration may lack the new type. This experiment deliberately leaves those caches alone. Test load order separately before relying on this approach in a larger mod set. Keep the key, element names and declaring type stable across upgrades.
