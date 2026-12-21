# Out of Options Rovers (Core)

Build and drive rovers in Kitten Space Agency on real wheels, motor-driven suspension and deformable soil. The core works on stock worlds with StarMap 0.5.4 or later. Its install folder and release tags use `ooo-rovers-core`.

Install [Out of Alignment Rovers](../ooo-rovers/README.md) for the official parts and seven ready-made rovers, or use any compatible asset-only part pack. The core ships no vehicle parts. Install both official packages with [One Way Works Spaceport](../ooo-launch-complex/README.md) to visit the launch complex, use its carts and drive on the Jazzy Rover Proving Grounds.
[Out of Power Systems](../ooo-electrics/README.md) adds optional LED fixtures for any vehicle.

The official rover parts are in the editor's Rovers category (wheels, hub motors, suspensions, rover cores, batteries, bodies and
a camera mast) and go on any body, a fuel tank, a panel or a strut as well as our own.
Resize wheels, hub motors and suspension independently in the editor. Their physical dimensions, masses, wheel inertia,
spring and tread stiffness, and motor ratings follow the chosen scale.

## Build a rover

Open **Mods > Out of Alignment Rovers** and choose **Build**. Click **Build Ready-made Rover** to select one of the
seven bundled rovers and open it in the stock vehicle editor. The Moon Buggy and Dune Runner have two
open rover seats. The picker identifies available designs and asks before replacing a populated assembly.

Or choose **Build from scratch** to open an empty editor. Scroll down the left parts catalogue to **Rovers**
and build on a chassis, tank, panel or strut. Add a core pointing forward, a battery, optional suspension,
hub motors and wheels. The Build page reports your assembly as you work, points out missing equipment and
shows the rover's forward direction. Choose **Frame assembly** to fit it in the orbit view. Use the stock Launch
panel to name the vehicle and select its launch body and site.

The window's section list switches between Build, Drive, Motors, Status, World, Physics tuning and Misc. Hide the
list with the title-strip icon and use the Section dropdown if you'd like a narrower window.

## Driving

- **W / S** set the speed up and down with a half-second pause at zero before reversing. Release to coast in the default Car mode, or hold the target in Sticky mode. **Shift** changes it three times as fast, **X** brakes
  to zero, **A / D** steer, **Q / E** crab, **J / L** turn on the spot, **I / K** ride lower or higher, **Space** brakes,
  **T** switches the rover on and off. On a rocket the rover leaves the rocket its keys until it stands on its own wheels.
- The HUD beside the navball shows speed, set speed, turn and lamps for brake, slip, wheels in the air, power and the clock.
  Click or drag its bar to set a speed. Click **Brake** on the gauge to set it to zero, or the lightning bolt beside the set-speed label to toggle rover power.
  **Sticky** and **Car** switch driving modes at the right end of the status-light row.
- **Reset** in the rover HUD clears stuck wheel and drive state, lifts the rover about half a metre and lets it settle back onto its wheels.
- **Mods > Out of Alignment Rovers > Physics Tuning** adjusts lateral terrain grip, grip response and steering at speed for the Earth, Moon or Mars profile. Changes apply live for the session.
- Wheels sink and slip in soft soil and climb what they can. A rover that loses wheels drives on with the rest.
- **Drive** shows the controlled rover, its drive mode, steering and aids. **Motors** adjusts all motors in flight
  or the editor, while **Status** displays power, range, distance, tipping angles and wheel readings.
  The driving HUD's **(i)** guide has a shortcut to Drive. The **Misc** page has **Stop All Rovers** and **Reset HUD Position**.
- Each motor's top speed and how fast it speeds up can be set while driving and in the editor; they are kept in designs.
  Power, limit, set speed, ride height, steering mode and aids are kept in your saves.
- Two open rover seats in the Rovers category, a tube and webbing one and a bucket seat with a harness; kittens sit in
  them in helmets. Kittens in the seats add their weight. Out of power a rover rolls to a stop and drives again once charged.
- Boulders are only solid when the game's experimental Enable Collisions setting is on; the **World** page shows it and can turn it on. World also controls the tire-track budget.

Other mods can add wheels, motors and prebuilt rovers with asset XML alone. See the [part maker's guide](docs/rovers/making-parts.md) and [prebuilt contract](docs/contracts.md#asset-only-prebuilt-rovers).

Open **Mods > Out of Alignment Rovers** in the vehicle editor to load a registered design. To install a design for the stock
**Vehicle Saves** and **Launch Existing Vehicle** menus, put its folder with `vehicle.xml` and `meta.toml` in the KSA
instance's `Vehicles` folder.

Remaining work includes dust and the final art of the parts. Faults we know: [docs/known-issues.md](docs/known-issues.md).

## Time compression

Time compression always works at the speed you choose. Only while a rover really drives does the clock run slower,
and it speeds up again by itself as soon as the rover stands. A rover that is off, parked, or not on the ground costs
nothing, so orbits run as fast as ever.

## For developers

[Agent instructions](AGENTS.md), [documentation](docs/index.md) and [part maker's guide](docs/rovers/making-parts.md).

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-rovers/OutOfAlignmentRovers.slnx -c Release
python3 mods/ooo-rovers/tools/check-parts.py
```
