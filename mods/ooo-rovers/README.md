# Out of Alignment Rovers

Build and drive rovers in Kitten Space Agency on real wheels, motor-driven suspension and deformable soil. Choose one of
nine ready-made rovers or build your own from independently resizable wheels, hub motors, suspensions, rover cores,
batteries, chassis, truck frames, open seats, rally lamps and a camera mast. Explore stock worlds from Earth to the Moon and Mars.

![Rover and its two kittens on the Moon at night](docs/media/screen1.webp)

## Build a rover

Choose **File > Launch Existing Vehicle**. Look for Scout, Surveyor, Hauler, Plank, TankCrawler, MoonBuggy,
DuneRunner, EarthBaja and MarsBaja. The last four have open seats for two kittens.

MoonBuggy and DuneRunner start with four-wheel drive and front-wheel steering. To steer with all four wheels,
open each rear wheel's part menu and check **Steering**. Save your edited design under a new name to keep it.

To build your own, choose **File > Build New Vehicle**. Find the parts in the editor's **Rovers** category and build on
one of our chassis, a fuel tank, a panel or a strut. Add a core pointing forward, a battery, optional suspension, hub motors
and wheels. Resize wheels, motors and suspension independently. Their physical dimensions, masses, wheel inertia, spring
and tread stiffness, and motor ratings follow the chosen scale.

**Mods > Out of Alignment Rovers > Build** reports your assembly as you work, points out missing equipment and shows the rover's forward direction.
Choose **Frame assembly** to fit it in the orbit view. Use the stock Launch panel to name the vehicle and select its launch
body and site. Kittens in the open seats sit with their helmets on and add their weight to the rover.

The Earth and Mars Baja are fast long-travel trucks with room for your mission. Attach equipment to the nodes and surfaces of
their trays and decks, and extend them with the game's structural panels: a 1 x 1 m panel or the ends of two 2 x 0.5 m panels snap
to the lips at the front and at the rear, and the straight 2 m sides take panels up to 2 m long. Their **Rally Lamps** are separate parts that fit any rover, alone or in a row. Switch them on
with Light Switch and aim them with Actuate.

![Two-seat rover climbing a ramp at Jazzy Rover Proving Grounds](docs/media/screen2.webp)

In the editor, open the core's part menu and set **Rover launch defaults**. Choose power, Car or Sticky,
steering mode, TRAC, STEER, downhill hold, speed limit and ride height. A speed limit of zero uses the
motors' limits. Saving a game keeps your current controls, odometer and suspension position in the game XML.
Exporting a driven rover keeps its original launch defaults and starts the next trip with a fresh odometer.

## Driving

On a craft with both a rover core and a command pod or probe, right-click the rover core and choose
**Control From Here** to show the rover HUD and drive. Choose the capsule to hand the keys back to KSA,
clear the drive target and hide the rover HUD. Clearing the selection returns a mixed craft to flight
controls. Ordinary rovers use their core automatically.

- **W / S** increase or decrease speed, with a 250 ms pause at zero before reversing. Release to coast in the default
  Car mode, or hold the target speed in Sticky mode. **Shift** changes speed three times as fast and **X** brakes to zero.
- **A / D** steer, **Q / E** crab, **J / L** turn on the spot, **I / K** lower or raise the ride height, **Space** brakes and
  **T** toggles rover power. A rover carried by a rocket leaves the rocket its keys until it stands on its own wheels.
- Click or drag the HUD's speed bar to set a target, adjust the driving aids, toggle power, or use the brake and spin controls
  directly. Switch between Sticky and Car at the right end of the status-light row.
- The HUD's 2×2 grid has **(i)** and power above the collider view and settings cog. The cog toggles the same window
  as **Mods > Out of Alignment Rovers**. **(i)** opens the controls and status guide. **TELEM** reveals per-wheel torque, contact count and stall
  warnings, with a **SETTINGS** panel for each wheel. Its **TRQ** and **STR** sliders limit torque and steering rate,
  with one lock to link the wheels. Use the camera button beside **RESET** to watch individual wheels
  and suspension in movable camera windows.
- **RESET** clears stuck wheel and drive state, lifts the rover about half a metre and lets it settle onto its wheels.

![Crew crossing rocky terrain](docs/media/screen3.webp)

## Wheels, suspension and soil

- Wheels sink and slip in soft soil, climb obstacles and keep the rover moving even if some wheels are lost. Moving wheels
  leave tire tracks saved with the game, with an adjustable budget of up to 8,192 marks.
- Enable experimental wheel dust in **Visual effects** to see slipping tires throw grit and fine dust. Adjust the amount or
  turn off fine dust to reduce rendering cost.
- Adjust each motor's top speed and acceleration in flight or the editor. Tune stall torque and no-load RPM up to 5× and 3×
  their rated values, respectively. Wheel torque caps are independent of those settings.
- Set each wheel to drive, freespin or locked and choose which wheels steer. Click **TRAC** or **STEER** on
  the HUD to cycle **Off → 1 → 2 → 3 → Off**, or select a level directly on the **Drive** page. Both start at 1
  on the Moon Buggy and Dune Runner and at 2 on the other seven rovers. Each rover saves its own settings.
  **TRAC** reduces wheelspin. **STEER** limits tight turns at speed.
  Try STEER 1 if you want more turn and can accept some sliding. Level 3 gives the full correction.
- Green bars show the selected level. The dot on the left turns gold when the aid intervenes. Holding Left Shift
  temporarily bypasses TRAC. **HOLD** switches the automatic downhill brake on or off.
  The HUD also shows signed wheel push and gravity.
- Rovers consume battery power. A rover rolls to a stop when it runs out and can drive again when recharged.
- Boulders become solid when the game's experimental **Enable Collisions** setting is enabled. The rover console's **World**
  page can turn it on and manage the tire-track budget.
- Time compression always works at your chosen speed. Only while a rover really drives does the clock pace slow down, and
  it speeds up again automatically when the rover stands. Parked and airborne rovers leave normal orbital time compression available.

![Rover throwing dust as its suspension articulates over uneven ground](docs/media/screen4.webp)

## Rover console

The section list switches between Build, Drive, Motors, Status, World, Physics tuning and Misc. Hide the list using the
title-strip icon and select sections from the dropdown to make the window narrower.

- **Drive** shows the controlled rover, driving mode, steering and aids. **Motors** adjusts all motors in flight or the editor.
- **Status** displays power, range, distance, tipping angles and wheel readings. Settings and power state are kept in
  designs and saves as appropriate.
- **Physics tuning > Grip at speed** reduces sideways sliding on soil as you speed up. The 100% default matches
  the previous maximum of 5×. Choose 50% to 200% to adjust the response. It applies live to all rovers and stays saved. On the Moon it
  builds from 1 to 6 m/s. It kicks in later in stronger gravity.
- With **STEER** on, the extra grip lets you take tighter turns at medium speeds in low gravity. In **Physics tuning**,
  select the terrain profile and raise **Steering at speed** above 100% for tighter turns, up to 150%. STEER 3 applies
  the full rollover limit. Lower levels let you turn past it. Terrain adjustments last for the session. **Misc** has **Stop All Rovers** and **Reset HUD Position**.

## Media

![Survey rover climbing a rock on Mars](docs/media/screen5.webp)

![Open-seat rover on Mars with tire tracks visible behind it](docs/media/screen6.webp)

![Rover driving across the lunar surface](docs/media/screen7.webp)

![A close-up of the rover wheels and suspension on rocky terrain](docs/media/screen8.webp)

## Install

Install **Out of Alignment Rovers** in Borea. It requires [Out of Options Rovers (Core)](../ooo-rovers-core/README.md)
for the simulation and StarMap 0.5.4 or later. Borea installs the required dependency automatically. For a manual install,
enable both `ooo-rovers` and `ooo-rovers-core` in KSA with StarMap. At startup the core installs the nine templates in the active
instance's Vehicles folder. It refreshes the XML and metadata in its own `ooo-rovers-*` folders on each startup.
If you already have a save with the same name elsewhere on first install, the game keeps your version.
Removing the mod leaves its templates in the instance.

For a dedicated driving course, visit [One Way Works Spaceport](../ooo-launch-complex/README.md) and its Jazzy Rover
Proving Grounds. [Out of Power Systems](../ooo-electrics/README.md) adds optional LED fixtures.

## For developers

Other mods can supply compatible rover parts and ready-made craft through ordinary KSA asset XML. See the
[part maker's guide](../ooo-rovers-core/docs/rovers/making-parts.md),
[prebuilt contract](../ooo-rovers-core/docs/contracts.md#asset-only-prebuilt-rovers),
[documentation](docs/index.md), [agent instructions](AGENTS.md) and [known issues](../ooo-rovers-core/docs/known-issues.md).

```sh
dotnet build mods/ooo-rovers-core/OutOfOptions.slnx -c Release
dotnet build mods/ooo-rovers/OutOfAlignmentRovers.slnx -c Release
python3 mods/ooo-rovers/tools/check-parts.py
```
