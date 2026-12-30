# ModsMenu (shared source)

Every mod's menu lives in StarMap's **Mods** menu. No mod draws a top-level menu of its own, and no mod looks
for the retired ModMenu companion mod or its `[ModMenuEntry]` attribute.

* **One action** (open the mod's window): register it with StarMap's own service,
  `IModMenuService.AddModMenuItem("<Mod>", action)` (constructor-injected; see floaty-mcfloatface, influenced,
  wing-walker). Dispose the returned handle on unload.
* **Several entries** (toggles, submenus, several windows): import this module and draw
  `Mods > <Mod> > entries` with `ModsMenu.Install(harmony, "<Mod>", DrawEntries)`. StarMap's service cannot
  add a submenu, so the helper postfixes `Program.DrawProgramMenusHook()` (the game's hook for mod menus, where
  StarMap draws its own Mods menu from a prefix) and relies on Dear ImGui appending to a menu already begun
  this frame under the same label. The menu therefore merges with StarMap's, and exists even when no mod
  registered a plain item.
* **A mod of several assemblies** imports the module into its entry assembly only and installs it once there:
  each compiled copy keeps its own static state and would draw its own `Mods > <Mod>` entry. The other assemblies
  hand the entry their submenus (unscience: submods implement `IModsMenuEntries` from `ksa-abstractions.lib`, and
  the host draws `Mods > Unscience > <submod> > entries` in submod order). Inside a `MeowSci.*` namespace write
  `ModsMenu.ModsMenu`: the bare name binds to the namespace `MeowSci.ModsMenu`.

```xml
<Import Project="$(RepoRoot)shared/ModsMenu/ModsMenu.props" />
```

```csharp
ModsMenu.Install(harmony, "Wobbly Windows", () =>
{
    if (ImGui.MenuItem("Enabled", default(ImString), settings.Enabled)) settings.Enabled = !settings.Enabled;
    if (ImGui.MenuItem("Settings")) window.Toggle();
});
```

The postfix keeps the auto-hiding menu bar open while the submenu is in use, reports the first exception the
callback throws through `onError` and swallows later ones. The game calls the hook for every menu bar it draws
(the main window first, then camera windows), so the callback can run more than once a frame.

State for bridge commands and scenarios (no build-specific coordinates needed):

* `Installed`, `Hook` (the patched method, to ask Harmony whether the patch is still there).
* `LastFrameBarShown` / `LastFrameOpen`, after `ModsMenu.EndFrame()` once per frame (for example from
  `[StarMapAfterGui]`): the hook ran / the submenu was open in the last interface pass (sky-fawkes).
* Main menu bar only, by ImGui frame: `HeaderFrame` and `ModsHeader` (the Mods header rect: min x, min y, max x,
  max y in ImGui coordinates), `ModHeaderFrame` and `ModHeader` (the mod's entry while Mods is open),
  `OpenFrame` (the submenu was open; compare with `ImGui.GetFrameCount()` inside the callback to record item
  rects for the main bar only), `FramesDrawn` (wobbly-windows' `wobble.state` and `menu` scenario: click the
  Mods header, hover the mod's entry for 30 frames, click an item).

`Uninstall()` forgets the callback and that state; the consumer unpatches its own Harmony id. Labels are
passed to ImGui as strings (`ImString` is a `ref struct` over a per-frame arena, so it cannot be cached).

Game touchpoints: `Program.DrawProgramMenusHook()` (public, empty, called inside the menu bar after the game's
own menus), `ImGuiHelper.BeginMenu(ImString, bool)`, `Program.HoveredViewport` / `IGameViewportLifecycle.SetMenuBarInUse`;
StarMap's `StarMap.Core/UI/ModMenu.cs` (label "Mods"). Rows: `docs/upgrade-ksa/mods/shared.md`.

Consumers: magic-legs, purr2d2, purrtty, sky-fawkes, unscience, wobbly-windows.
