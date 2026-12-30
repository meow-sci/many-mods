# Shared KSA abstractions (source)

The small part of unscience's `ksa-abstractions.lib` that Wing Walker also needs, kept once and
compiled into each consumer as source:

| File | What it is |
| --- | --- |
| `ISubmod.cs` | the submod panel contract (`Name`, `Tooltip`, `Initialize`, `Update`, `RenderContent`, ...) |
| `SubmodUI.cs` | padded content-area helpers for submod panels |
| `HotkeyGuard.cs` | Harmony prefix on `GameSettings.OnKeyAll` that swallows game hotkeys while an ImGui text field has focus |

Consumers import `KsaAbstractions.props`:

- `mods/unscience/ksa-abstractions.lib` (shipped as `MeowSci.KsaAbstractions.dll` in the unscience mod)
- `mods/wing-walker/lib` (shipped as `MeowSci.WingWalkerLib.dll` in the wing-walker mod)
- `mods/influenced` (`HotkeyGuard`, so typing a brand name fires no game hotkeys, and `SubmodUI` for its window)

The types keep the `MeowSci.KsaAbstractions` namespace so existing code is unchanged. Each mod gets its
own copy inside its entry assembly or private library. Each copy of `ISubmod` has its own runtime
type identity. StarMap also supports same-named private DLLs in separate mod contexts.
See [resolution and contract rules](../../docs/shared-code.md).

`HotkeyGuard` keeps its state per copy. When both mods are installed, each applies its own prefix to
`GameSettings.OnKeyAll` under its own Harmony id; both return the same answer, so the effect is the same
as one prefix. Changes here rebuild every consumer (each workflow watches `shared/KsaAbstractions/**`).
