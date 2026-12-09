# Shared media library (source)

A flat, copy-on-import file catalog and the ImGui filesystem browser that feeds it, compiled into each
consumer as source:

| File | What it is |
| --- | --- |
| `SharedFileLibrary.cs` | a folder of imported files of given extensions: scan, import (copy, never overwrite, size limit), quick links (`Places`: home, desktop, downloads, pictures and the library; `Drives`) |
| `LibraryFileBrowser.cs` | an ImGui window to browse the disk and import one file into a `SharedFileLibrary`. Places and drives are two rows of buttons that wrap to the window's width. Setting `ConsoleSignature` draws it in the game's console style (`KSA.ConsoleStyle` shell, `KSA.ConsoleWidgets` buttons, Cancel and Import in the footer), allocating nothing a frame; Influenced does, unscience keeps the plain window |

Consumers import `MediaLibrary.props`:

- `mods/unscience/ksa-abstractions.lib` (public API of `MeowSci.KsaAbstractions.dll`: the PNG, GLB and sound
  libraries of unscience's submods)
- `mods/influenced` (each brand's logo folder)

The types are `public` and keep the `MeowSci.KsaAbstractions` namespace because unscience's other assemblies use
them across assembly boundaries; each mod still gets its own copy inside its own assembly, so no assembly name is
shipped twice. The library takes its data root explicitly: each mod keeps its files in its own folder. Changes
here rebuild both mods (both workflows watch `shared/MediaLibrary/**`).
