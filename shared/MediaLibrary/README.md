# Shared media library (source)

A flat, copy-on-import file catalog and the ImGui filesystem browser that feeds it, compiled into each
consumer as source:

| File | What it is |
| --- | --- |
| `SharedFileLibrary.cs` | a folder of imported files of given extensions: scan, import (copy, never overwrite, size limit), quick links |
| `LibraryFileBrowser.cs` | an ImGui window to browse the disk and import one file into a `SharedFileLibrary` |

Consumers import `MediaLibrary.props`:

- `mods/unscience/ksa-abstractions.lib` (public API of `MeowSci.KsaAbstractions.dll`: the PNG, GLB and sound
  libraries of unscience's submods)
- `mods/influenced` (each brand's logo folder)

The types are `public` and keep the `MeowSci.KsaAbstractions` namespace because unscience's other assemblies use
them across assembly boundaries; each mod still gets its own copy inside its own assembly, so no assembly name is
shipped twice. The library takes its data root explicitly: each mod keeps its files in its own folder. Changes
here rebuild both mods (both workflows watch `shared/MediaLibrary/**`).
