---
type: Design
title: The cabin light and the IVA free camera
description: How the window sets the Floaty cabins' light (on or off, brightness, colour) without touching stock pods, why it ignores the vessel's lights key, the IVA free camera shared with unscience's Kitchen Sink, and the Place Camera in IVA button.
tags: [lighting, iva, camera, floaty-mcfloatface, shared]
resource: ../src/Game/CabinLights.cs
generated: { by: claude-code/opus-5.5, at: 2026-12-10T15:00:00Z }
status: stable
---

# The cabin light

The Floaty interior inherits the stock interior's components (`CoreIVASpaceAGameData.xml`): one room light (a point
light at X=-0.275 Z=-0.80, range 1.5 m, intensity 0.05, colour 1.0/0.9/0.7) and two face-fill lights in front of the
seated kittens (`DisableInIva`, for portraits and outside views, 0.5 each). The window's **Cabin Light** rows set
the room light of every Floaty pod: **Light** (on or off), **Brightness** (0 to 2, the slider moves its square root
so the dim end has room; 0.30 by default) and **Colour** (the console-style colour swatch, which opens ImGui's
colour picker). **Reset Light** puts all three back. The face-fill lights are left alone.

**Not touching stock pods.** Each `LightModule` reads intensity and colour from its `Template` every frame it
draws, and that template data is one object shared by every pod built from the same row. `CabinLights` makes one
copy of it (`MemberwiseClone`, then its own `FloatReference` and `ColorRgbReference`; `ColorRgbReference.Value` is
only computed in `OnDataLoad`, so it is called after each colour change) and points each Floaty room light's
`Template` at the copy. Stock pods keep the original. `Dispose` points them back.

**Why it ignores the lights key.** Stock, the room light is drawn only while `LightModule.IsActive`, which asks
`Part.IsLightSwitchedOff()`: the interior has no switch of its own, so `Part.ResolveLightSwitch` borrows the pod's
`PowerConsumer` light switch, the same one the vessel's lights key turns and the floodlights follow. A newly placed
pod starts with it off, so the cabin was dark, and 0.05 is dim even when it is on. `CabinLights` clears the
interior part's `LightSwitch` (and invalidates the tree's render membership, as the game does when it changes), so
the cabin light follows only the window's switch and draws no power; the lights key keeps the floodlights.
`Dispose` calls `ResolveLightSwitch` to give the switch back. Off is intensity 0.

`CabinLights.Apply` runs after every game frame (`[StarMapAfterOnFrame]`, so it also runs with the interface
hidden), adopts the room light of any new Floaty pod and writes a change once.

| Setting | Brightness | Looks like (IVA, night side) |
| --- | --- | --- |
| Stock | 0.05 | Panels barely readable. |
| Default | 0.30 | A lit cabin; the sticky notes read clearly. |
| Bright | 2.00 | Near white panels, not blown out. |

Between 0.3 and 0.6 the change is small (the tone mapper flattens it); the slider's square-root scale spends its
travel where the eye notices.

# The IVA free camera

**Free Camera** (in IVA only) leaves the seat: W A S D, R and F (or Space and Ctrl) move, the right mouse button
looks, scrolling changes the speed (also the **Speed** slider, 0.01 to 100 m/s on a log scale). **Return to Seat**
puts the camera back where it was. It is unscience's Kitchen Sink **Unlock IVA Camera**, lifted to
`shared/IvaCamera` so both mods compile the same code: `IvaCameraUnlock` replaces the main viewport's
`IVAController` with an `UnlockedIvaController` that delegates to a stock `FlyController` while the viewport stays
in IVA mode (IVA audio and rendering unchanged), and a postfix on `IVASeat.IsCameraInThisSeat` shows the seated
kitten's head while the camera is away. Changing camera mode, losing the vessel or the seat, or unloading the mod
hands the seat back; `FloatyRuntime.Update` calls `IvaCameraUnlock.Update` every frame for that.

Kitchen Sink also saves an unlocked camera with the game; Floaty does not (a load returns to the seat). With both
mods installed, each has its own copy; one refuses to unlock while the other's controller holds the viewport.

**Place Camera in IVA** (`CabinCamera.Place`, the full-width button at the top of the IVA Camera rows) does it all
from any camera mode: follows the chosen vessel (taking control of it, as clicking it would; IVA drops back to orbit
when the followed vessel changes under it, so it leaves IVA first), switches to IVA, sits in the Floaty interior's
seat (a vessel can carry other pods), unlocks the free camera and puts it at `CabinLayout.IvaViewPoint`: in the
cabin air on window A's side (+Y), just in front of the seat A kitten's helmet, looking across the cabin and a little
forward (`IvaViewTarget`) with the seats' up (-Z). The owner chose the framing from an in-game shot (2026-12-10):
the seat A kitten in profile at the left, window B at the top middle, the spawn point and anything just released in
the middle, the instrument panel's notes at the right. It used to look at the seat B kitten's face from window A,
which put the released indicators at the edge and a kitten face filling the view. The move is
`IvaCameraUnlock.PlaceInCabin`, which Floaty adds to its copy of the shared class in `IvaCameraVehicles.cs` (a
partial class, so it reaches the active controller): the same part-to-camera transforms as `ReturnToSeat`, then
`RestorePose`. Kept out of `shared/` because only Floaty knows this cabin, and a change there would release
unscience as well. The harness's test vehicle has no crew, so in tests the view shows seat B's empty headrest.

The shared code asks each consumer how to find a vehicle by id (`FindVehicle`, a partial method); Floaty's is in
`src/Game/IvaCameraVehicles.cs`.

# Game seams

`LightModule.Template`, `LightModule.IsActive`, `LightModule.TemplateData` (`Intensity`, `ColorRgb`,
`DisableInIva`), `ColorRgbReference.OnDataLoad`, `Part.LightSwitch`, `Part.ResolveLightSwitch`,
`PartTreeRenderData.InvalidateMembership`; for the camera, the seams in `shared/IvaCamera/README.md`.
