# RadialMenu

A BRUTAL ImGui wheel with one to twelve clockwise slots per page. It handles placement, scaling, pointer hit testing, highlights, centered captions, tooltips, nested pages and dismissal. The host supplies its own data, optional icons and actions. No KSA game objects, patches, hotkeys or settings files are required by the library.

## Build and reuse

Build the standalone project with the repository's pinned host assemblies.

```sh
dotnet build shared/RadialMenu/RadialMenu.csproj -c Release
```

Tools and tests can reference the csproj directly. For an independently installed mod, import the same source into its own assembly. Add the host references below if the project does not already have them. Watch `shared/RadialMenu/**` in that mod's workflow. Multiple mods can then use different revisions without shipping competing copies of the DLL.

```xml
<ItemGroup>
  <HostAssembly Include="Brutal.Core;Brutal.Collections;Brutal.Numerics;Brutal.ImGui;Brutal.ImGui.Abstractions;Brutal.Strings" />
</ItemGroup>
<Import Project="$(RepoRoot)shared/RadialMenu/RadialMenu.props" />
```

## Example

Create a fresh menu when opening it. Keep the instance across frames. Use a unique window ID per menu and call `Draw` once per active ImGui frame.

```csharp
using MeowSci.RadialMenu;

internal sealed class ToolsWheel
{
    private RadialMenu<string>? _menu;
    public string? LastTool { get; private set; }

    public void Open()
    {
        _menu = new("example-tools", new("Tools", ["Select", "Shapes"]))
        {
            Submenu = item => item == "Shapes" ? new("Shapes", ["Box", "Sphere"]) : null
        };
    }

    public void Draw()
    {
        if (_menu == null) return;
        var result = _menu.Draw(
            (item, hovered) => new RadialButton(item),
            (index, item) =>
            {
                LastTool = item;
                return RadialResult.Close;
            });
        if (result != RadialResult.KeepOpen) _menu = null;
    }
}
```

- The first draw anchors at the pointer. Call `AnchorAtPointer()` when opening to capture an earlier position. Keep each page's visible item list stable while it is open.
- Set `Scale` for the wheel diameter, icons and hit areas. Set `TextScale` independently for labels, the hub and tooltips. Both default to `1` and use the game font and viewport to determine their normal size. Conductor uses `Scale = .75f, TextScale = 1` for a smaller wheel with full-size text. Long captions still fit within their slots.
- The description callback returns a `RadialButton`. Use `SecondLine` for equal-size centered lines, `Subtitle` for a smaller secondary caption, or `EmptyHint` for a dot with a hover prompt. An optional icon delegate gets the foreground draw list, center, scale and foreground color. Compute expensive tooltip text only when hovered.
- Set `RadialButton.IndicatorColor` to any `ImColor8` for a status circle beside the icon, or above the label when there is no icon. Return `null` for no circle. The indicator uses the wheel scale and shares the slot’s hit area. The host supplies the current color each draw.
- Clicking a folder opens the page returned by `Submenu`. The center and right click go back one page. At the root, right click returns `Close`, and the center returns `RootHub` for an optional host action. Set `HubLabel` to name that action. Clicking outside or in a gap returns `Close`.
- An item callback receives its zero-based slot and value. Return `Close` to dismiss immediately. Return `KeepOpen` to stay on the page, optionally setting `Message` for feedback. `Path` lists parent items from the root. `Select` supports non-pointer activation with the same behavior.
- The host owns hotkeys, Escape, mouse suppression in the game, and when the menu is available. Discard the instance to cancel.

The [Dance Party adapter](../../mods/dance-party/src/Wheel.cs) shows custom icons and linked audio captions. Its [tests](../../mods/dance-party/tests/Program.cs) exercise layout and navigation through the standalone assembly. The [HUD scenario](../../mods/dance-party/tests/game/scenarios/hud.json) exercises pointer input in the game.
