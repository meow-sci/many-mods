---
type: Guide
description: How to make a rover wheel, motor, suspension, core, battery or chassis of your own in an asset-only mod - every OutOfOptions element and attribute with unit, range, default and what it changes on the ground.
---

# Making rover parts

A rover part is an ordinary KSA part (XML, a mesh, textures) with one element of ours inside `<Part><Components>`. With
OutOfOptions installed, every loaded part that carries one is a rover part, whichever mod brought it; no code and no file in
our folder. Enable `ooo-rovers-core` alongside your asset-only mod; the official `ooo-rovers` asset pack is optional. Declare your normal asset documents in `mod.toml`. To offer a native ready-made rover, see [the prebuilt XML contract](../contracts.md#asset-only-prebuilt-rovers). The sample `tests/game/mods/ooo-rovers-sample-wheel/` is a whole wheel mod made from this page (the
`sample-wheel` scenario drives it). The official pack's 27 parts in `mods/ooo-rovers/assets/OutOfOptionsRovers.xml` write out every attribute and are complete
examples to copy; [parts.md](../../../ooo-rovers/docs/rovers/parts.md) says why each number is what it is.

## A wheel, from mesh to rolling

1. **Axes.** Part axes are +X up, +Y outboard (to the right on a chassis), +Z forward. A wheel turns about Y.
2. **Mesh.** Model the wheel round its centre and export a GLB; list it in a `MeshAtlas`, with your own mesh names (names are
   shared by all mods). Give it a `PbrMaterial` like any part.
3. **Sub-part.** Put the turning mesh in a `SubPart` and use it in the part with `Key="Wheel"`: that key is how OutOfOptions finds
   what turns (a second turning sub-part may be keyed `Inner`; motors turn `Rotor`). Do not give the turning sub-part a collider
   the size of the wheel: the simulation is the wheel. A small hub cylinder is fine.
4. **Connectors.** `Hub` where it meets a motor or suspension hub, and a `Surface` one at the same place with
   `<Flags>ToSurface</Flags>` so it can sit on a face too. The connector's +X points along the wheel's axle, outward.
5. **Mass.** `InertMasses` / `CustomMass` as for any part: it is the wheel's mass in the simulation too.
6. **The element.** `<Components><OutOfOptionsWheel Radius="0.131" Width="0.16" RadialStiffness="50000" CentreY="-0.02" /></Components>`.
   Only `Radius`, `Width` and `RadialStiffness` are required.
7. **Editor tag.** `<EditorTag Ref="Rovers" />` puts it beside ours and makes its existing MeshView or PhysicsCollider eligible for surface attachment.
8. **Build a rover:** chassis, a rover core (any part with `OutOfOptionsCore`), a battery, a motor (`OutOfOptionsMotor`) on a suspension or
   chassis, your wheel on the motor's outer connector. Launch it on the ground and hold W.

A part missing a required attribute is left out of the rovers with one log line naming mod, part and attribute; a number
out of range likewise (`rovers: <mod id>: wheel <part id> has radius ... outside ...`). Other parts, the system and the game go on.

## Elements

Numbers are SI (metres, kilograms, newtons, seconds, watts), angles in radians, places and directions in part axes, given as
child elements `<Name X=".." Y=".." Z=".." />`. "From the part" means the sum of the part's `CustomMass` masses.
Author the dimensions and ratings at scale 1. The game and OutOfOptions handle instance resizing according to the
[editor scale rules](physics.md#editor-scale) for any part with these elements, including asset-only mods.

### OutOfOptionsWheel

| Attribute | Unit | Range | Default | On the ground |
|---|---|---|---|---|
| `Radius` | m | 0.02 to 3 | required | rolling radius: speed per turn, what it climbs (about a radius) |
| `Width` | m | 0.01 to 2 | required | contact width: sinkage and grip in soft soil |
| `RadialStiffness` | N/m | 100 to 1e8 | required | how far the tyre flattens under load; soft wheels carry on a longer patch |
| `CrownDrop` | m | 0 to Radius/2 | 0 | rounding of the tread across its width: edges touch later on a tilt |
| `SpinInertia` | kg m² | above 0, at most mass x Radius² | 0.7 x mass x Radius² | how hard it is to spin up and stop |
| `StopTravel` | m | 0 to Radius | 0 | flattening at which a hard stop takes over (woven and spring wheels) |
| `StopStiffness` | N/m | 0 to 1e9 | 0 | stiffness of that stop |
| `Grousers` | count | 0 to 1000 | 0 | tread bars round the wheel: grip in loose soil |
| `GrouserHeight` | m | 0 to 0.1 | 0 | their height |
| `RockGrip` | - | 0 to 2 | 0.7 | friction on rock and hard ground |
| `RollingResistance` | - | 0 to 0.5 | 0.01 | drag per unit load on hard ground |
| `CentreY` | m | -2 to 2 | 0 | where along the axle the wheel's middle is, from the part origin |
| `HitSound` (child) | | [a sound](#sounds) | wheel thud | what is heard when the wheel hits the ground hard |

Mass from the part (0.05 to 5000 kg).

### OutOfOptionsMotor

| Attribute | Unit | Range | Default | On the ground |
|---|---|---|---|---|
| `StallTorque` | N m | 0.01 to 1e5 | required | push from rest: what it climbs and how it pulls away |
| `PeakPower` | W | 0.1 to 1e7 | required | power at speed: top speed on a slope |
| `NoLoadSpeed` | rad/s | 0.1 to 1000 | required | fastest the wheel turns |
| `Efficiency` | - | 0.05 to 1 | 0.8 | battery power drawn per power delivered |
| `BrakeTorque` | N m | 0 to 1e6 | 2 x StallTorque | holding force with the brake on |
| `CopperLoss` | W/(N m)² | 0 to 100 | 0 | heat at high torque, from the battery |
| `Diameter`, `Length` | m | length 0 to 5 | 0 | size of the motor body (length places the hub) |
| `SpeedChange` | m/s per s | 0.05 to 20 | 1 | How fast W and S change the set speed before a player override. Hub motors S, M, L and XL use 1, 2, 4 and 6 respectively. The golf cart uses 6. |
| `LowSound`, `HighSound` (children) | | [loops](#sounds) | hub motor | the motor's running sound at low and at high notes |

Mass from the part (0.01 to 5000 kg). Power draw shows on the part's own `PowerConsumer`.

### OutOfOptionsCorner (a sprung, optionally steered corner)

| Attribute | Unit | Range | Default | On the ground |
|---|---|---|---|---|
| `Hub` (child) | m | within 10 m | required | wheel hub at rest |
| `Pivot` (child) | m | within 10 m | required | arm hinge |
| `PivotAxis` (child) | - | not zero | required | hinge axis |
| `TravelUp`, `TravelDown` | m | 0.001 to 2 | required | travel from rest each way |
| `WheelRateMin`, `WheelRateMax` | N/m | 1 to 1e7, max not below min | required | spring at the wheel; it tunes itself between them to the rover's weight |
| `DampingBump`, `DampingRebound` | ratio | 0 to 3 | 0.3, 0.5 | damping going up and down |
| `SteerMax` | rad | 0 to π/2 | 0 (does not steer) | steering lock |
| `SteerRate` | rad/s | 0 to 20 | 0 | how fast it steers |
| `SteerPivot`, `SteerAxis` (children) | m, - | within 10 m | Hub, (1,0,0) | kingpin |
| `HubConnector` | key | | `Hub` | the connector the wheel or motor hangs on |
| `MassMoving` | kg | 0 to the part's mass | 0 | mass moving with the wheel |
| `MassCentreMoving` (child) | m | within 10 m | Hub | where it is |
| `TieOuter` (child) | m | within 10 m | none | outer end of the drawn steering tie, for posing |

Mass from the part.

### OutOfOptionsRockerBogie (one side; a left and a right on one craft share a differential)

Required: `Side` (`left` or `right`), `Pivot`, `PivotAxis`, `BogiePivot`, `HubFront`, `HubMiddle`, `HubRear` (children, m),
`RockerLimit`, `BogieLimit` (rad, above 0 to π/2), `MassRocker`, `MassBogie` (kg, 0.01 to 5000), `Wheelbase` (m, 0 to 10).
Defaults: `Size` "" (a label), `SteerMax` 0, `SteerRate` 0, `SteerPivotFront`/`SteerPivotRear` the front and rear hubs,
`SteerAxis` (1,0,0), `MassBase` 0, `MassCentreRocker` the pivot, `MassCentreBogie` the bogie pivot, `CentreOfMassBehindPivot` 0.
The part's mass should be the three masses together; the simulation uses those three.

### OutOfOptionsCore, OutOfOptionsBattery, OutOfOptionsChassis

Any part with `OutOfOptionsCore` automatically gets **Rover launch defaults** in the editor. The core mod adds
the module and writes its [settings](integration.md#saving) when edited. Leave the save components out of templates.

Nothing is required. A craft with an `OutOfOptionsCore` part and wheels on motors is a rover you can drive. `Size` (child, m, up to 50
a side) is the outer box for the build checks; `OutOfOptionsCore` `Battery` (J) and `Draw` (W) and `OutOfOptionsBattery` `Energy` (J) say
what the part is for the catalogue, while the energy itself is the part's own game `Battery` module. Mass from the part
(0.01 to 1e5 kg). `OutOfOptionsChassis` also takes `LightCrunchSound`, `HeavyCrunchSound` and `ScrapeSound` (children, [sounds](#sounds)):
what is heard when the craft hits something with anything but its wheels, gently or in a crash, and while it drags along the ground.

### OutOfOptionsSeat (a crew seat open to space)

`<OutOfOptionsSeat Key="OpenSeat" />`, no attributes. Every game `IVASeat` on the part shows its kitten in a helmet with helmet ears,
on every craft and in the editor, also when the craft is not the one the player controls (the game draws crew only inside the
controlled craft's cabin); in the kitten's own view the helmet is hidden. Picking the part up or copying it in the editor
lets its kitten go, so no kitten sits in two places. Nothing else changes: the seat, its eye point, `Control`, `Habitat`, tanks,
`EVADoor` and colliders are the game's own XML. Wing Walker's External Seat is the model: `IVASeat Key="CrewSeat"`, +X
forward, -Z up. The key may repeat another component's (the game refuses only two components of one type with one key). It is
not a rover part: the catalogue and the rover checks never see it.

## Sounds

Every rover has sounds without a word in its parts. A wheel, motor or chassis can name its own instead, each in an optional child element:

```xml
<OutOfOptionsMotor StallTorque="215" PeakPower="2800" NoLoadSpeed="29.16">
  <LowSound Ref="MyMotorHum" Hz="100" />
  <HighSound Ref="OutOfOptionsRoverMotorHigh" Volume="0.6" />
</OutOfOptionsMotor>
```

| Attribute | Range | Default | What it does |
|---|---|---|---|
| `Ref` | | required | the `Id` of any `<Sound>` in any loaded mod: yours, the game's or one of the defaults below |
| `Volume` | 0 to 2 | 1 | loudness against the default; 0 is silent. The player's own volumes apply on top |
| `Hz` (motor sounds only) | 20 to 5000 | the default loop's note | the note your loop was recorded at. The mod shifts its pitch from there to the motor's note |

The defaults come with `ooo-rovers-core` (`assets/RoverSounds.xml`). Their ids are public, and so are those of their files
(`<id>_File`, or `<id>1_File` to `<id>3_File` for the hits) and of the two distance settings, `OutOfOptionsRoverMotorSpatial` and
`OutOfOptionsRoverImpactSpatial`, which your own `<Sound>` can use:

| Element | Default `Ref` | Kind |
|---|---|---|
| `LowSound` | `OutOfOptionsRoverMotorLow` | loop at 120 Hz, heard alone below 100 Hz |
| `HighSound` | `OutOfOptionsRoverMotorHigh` | loop at 480 Hz, heard alone above 200 Hz. Both loops play in between |
| `HitSound` | `OutOfOptionsRoverThud` | one of three thuds |
| `LightCrunchSound` | `OutOfOptionsRoverCrunchLight` | one of three crunches |
| `HeavyCrunchSound` | `OutOfOptionsRoverCrunchHeavy` | one of three crunches |
| `ScrapeSound` | `OutOfOptionsRoverScrape` | loop |

A sound of your own is ordinary game XML in one of your asset documents. Mono files are placed in 3D:

```xml
<SoundFile Path="Audio/hum.ogg" Id="MyMotorHum_File">
  <Loop RandomStartTime="true"><Start Value="2205" Unit="Pcm" /><End Value="24254" Unit="Pcm" /></Loop>
</SoundFile>
<Sound Id="MyMotorHum" SimSpeed="Ignore" Priority="140">
  <SpatialSoundData Ref="OutOfOptionsRoverMotorSpatial" />
  <Channel Ref="SfxChannel" />
  <SoundFiles><SoundFile Ref="MyMotorHum_File" /></SoundFiles>
</Sound>
```

* What you leave out stays the default, sound by sound.
* `Ref` takes a plain `<Sound>`, not a `<MultiSound>` or another compound.
* Motor and scrape sounds need a `Loop`. Without one they stop and start again. Hits need sounds that end; a loop is cut after 8 s.
* For a motor with a single loop, name it in both `LowSound` and `HighSound` with the same `Hz`. A higher `Hz` makes a motor sound lower.
* The motors on one side of a rover are heard as one. If they differ, the strongest one's sounds are used (the first of equals).
* A rover's chassis sounds come from its first chassis part, in the order the craft was built, that names any. Wheels are heard one by one.
* A `Ref` nobody has makes the game refuse the whole part, as with its own parts: the log names mod, file, part and element, and the
  part is hidden from the editor. A `Volume` or `Hz` out of range only brings the default sound back, with one log line.

The sample mod's `SampleSounds.xml` has a motor, a wheel and a chassis with sounds of their own.

## Without OutOfOptions

The game does not know our elements: it logs one content error per part, `<OutOfOptionsWheel> is not bound by the type being read`,
and `N content error(s) while loading`, with no window; the part itself still loads, as a plain part that does not roll (read
from `ContentDeserializer` and `ModLibrary.PrintContentErrors`, not run). Name OutOfOptions (`ooo-rovers-core`) as a dependency of your mod.

## When the game gets wheels of its own

These elements then go, with a page on moving over ([contracts.md](../contracts.md), rule 6). Until then they are public: added
to, never renamed or given another meaning.
