# Carbon Nite Nite

An **Out of Options** cryotube for a single kitten. Carbonite shields against radiation. Cooling suspends the kitten’s need for air, scrubbers, drinking water and meals.

![The open cryotube with its blue cabin lights on above the aurora](docs/media/screen1.webp)

## Using a tube

1. Find **Carbon Nite Nite Cryotube** under **Life Support** or **Radial**. Mount the back directly to a crew cabin or use the snap points on the top, bottom, left, right and back. The glass front has no connector. Leave room on the left for the door to swing 155° open.
2. Send a kitten on EVA. Keep the suit within **15 m of the centre of the glass** and in front of the chamber. Choose **Show capture cone** in the chamber’s right-click menu or details window to see the eligible area in 3D. Use **Hide capture cone** to switch it off. Each chamber remembers its setting in the flight save.
3. Right-click the chamber or open **Mods → Carbon Nite Nite** on its vessel. Choose an **EVA kitten** and press **Enter stasis**. The gold button is ready to use. A red outline marks a blocked action, with a short reason above it for the selected kitten. Keep the path clear of other parts.
4. The arm reaches out and catches the suit. Moving out of range before contact cancels retrieval. Starting either animation selects the vessel and focuses the camera on this cryotube. On contact the game boards the kitten. The helmet retracts, the foil rolls down and frost spreads across the glass. Red means vacant. Green means occupied.
5. Choose **Wake** to reverse the sequence. The helmet and backpack return and the arm pushes the kitten through the open hatch. The camera stays on the tube and you keep control of the vessel. Select the released kitten to fly on EVA. Leave the front clear and keep suit supplies available. If KSA refuses EVA, the kitten stays protected.

![The retrieval arm reaching an EVA kitten over Earth](docs/media/screen2.webp)

The crew readout shows **Cryotube · Carbonite** while the kitten is in stasis. The roster and portrait also show **Carbonite** with life support enabled. The two voice lines use the game's effects volume and play only on entry.

The crew portrait shows the kitten’s actual carbonite imprint. **Move** and **EVA** stay disabled while the kitten sleeps, even with spare cabin seats. Use **Wake** to release them. An empty tube is reserved for **Enter stasis**. You can’t move a kitten into one or board it through an EVA hatch. IVA skips empty and occupied cryotubes when you enter the cabin or press **C** to change seats.

The dot-matrix display above the glass shows **VACANT** in red. Select a kitten to preview their name in amber. Watch for **GRABBING**, **SEALING** and a scan across **−196°C** as the frost spreads. The frozen kitten’s name glows cyan. Long names scroll. **THAWING** pulses amber on wake. The temperature is decorative.

**Power** comes from batteries wired to the chamber. Allow **100 J** to start retrieval and **50 J** to wake the kitten. An empty or frozen pod draws **0 W**. A low battery disables the action and leaves the kitten where they are. If an EVA drifts out of reach after the arm starts, the launch energy is already spent. Keep enough charge for the trip home.

Each freeze randomly chooses one of five foil poses. Flight saves keep the same pose.

**Keep an awake pilot or a probe for control.** A sleeper cannot pilot, transfer or EVA. Existing sickness and radiation exposure are preserved. KSA 6121 has no biological aging statistic. Mission clocks continue. The device does not prevent destruction of the craft.

## In orbit

| Freeze | Stasis |
| --- | --- |
| ![Carbonite foil unrolling over the kitten](docs/media/screen3.webp) | ![A frozen kitten reaching toward the glass above the aurora](docs/media/screen4.webp) |
| **Thaw** | **Another frozen pose** |
| ![Frost clearing as the display reads THAWING](docs/media/screen5.webp) | ![A kitten braced against the carbonite in daylight above Earth](docs/media/screen6.webp) |

## Development status

This branch contains the Blender design and the code for KSA 2026.12.16.6121 with StarMap 0.5.4. The Release zip includes the native mesh atlas and texture maps. The [listing screenshots](docs/media/) were captured in game at 1920×1080. To tune costs, edit `FreezeJoules` and `WakeJoules` in [the part XML](assets/CarbonNiteNite.xml). A value of zero makes that operation free.

See [implementation](docs/overview.md), [verification](docs/game-tests.md) and [CPU and GPU profiling](docs/performance.md).
