# Wing Walker

Native **External Seat** and **Standing Mount** parts for Kitten Space Agency: put kittens on the outside
of any vessel, with a **Beverage Cooler** for their supplies. Mod id `wing-walker`; releases are tagged `wing-walker-1.N.0`. Requires StarMap 0.5 or later.

## Moved out of unscience

Until the move into the many-mods repository, Wing Walker shipped inside **unscience**. It is now its own
mod, and unscience no longer contains it. What changes for players:

- **Install `wing-walker` next to unscience** (or on its own) to keep the two parts. Update unscience at the
  same time: an older unscience still contains Wing Walker, and loading both defines the same parts twice.
- **Existing craft and saves keep working.** The part IDs (`Unscience_WingWalker_Seated`,
  `Unscience_WingWalker_Standing`), mesh/texture paths and every native save field are unchanged. KSA owns all
  Wing Walker state (part, seat assignment, crew, life support); Wing Walker never wrote settings or a sidecar
  under unscience's folder, so there is nothing to migrate.
- **The information panel moved** from a section of the Unscience Toolbox (F11) to its own window, opened from
  the game's **Mods** menu (**Wing Walker: Info**). F11 still opens the unscience toolbox only.
- **The Beverage Cooler moved here too** (2026-12-11, after the seats). The same rule applies: update unscience and
  Wing Walker together. An older unscience beside this version defines the cooler twice, and a newer unscience
  without Wing Walker leaves craft with a cooler missing that part. Its part IDs (`Unscience_Cooler_Red`,
  `Unscience_Cooler_StainlessSteel`), supplies and lid state are unchanged.
- unscience's saved toolbox layout may keep a harmless, unused "Wing Walker" header entry.

## Use

In the editor, find **External Seat** or **Standing Mount** in their own **Wing Walker** category
(they no longer appear under Capsules; the category opens once the craft has a part to mount on),
then assign a kitten with the native Crew controls. In flight, a kitten can board near the entry point
and leave using the crew portrait's EVA action. Supplies are finite, the mounts have no radiation shielding, and their surface connections are not habitat passages. Each mount is a command
point (KSA 5901): an able kitten in it can fly the vessel, so a craft crewed only by riders stays
controllable. The part menu offers "Control from here". Food
and scrubber supplies are local and isolated by default. There are no feature
toggles. Native crew, part and life-support state are saved by KSA without a new sidecar.

Place mounts and set symmetry before assigning crew. Selecting/picking up a mount or starting a
gizmo move unassigns its kitten; selecting a parent includes external mounts below it. Symmetry
and copying clear external-seat crew before cloning, so kitten names are never duplicated by
those operations. Reassign each kitten after placement. Stock seats and unrelated mounts are
unchanged; the native editor records the crew change for history and saves.

### Beverage Cooler

A surface-mounted supplies locker in **Red** or **Stainless Steel** (the editor's variant control), also in the
**Wing Walker** category. It holds 12 meals and 2 CO₂ scrubber canisters, and the part's **Actuate** slider opens the
lid. A cabin reaches it only through a habitat passage; a kitten on EVA can take supplies within 2 m. KSA saves the
finish, the supplies and the lid. [More](docs/beverage-cooler.md).

## Parts and art

Both mounts are intended to show a helmeted occupant, with the Standing Mount standing upright.
The appearance fix awaits a native visual retest.
Standing Mount uses two simple brown leather straps over the boots, with subtle stitching;
External Seat is a dingy, heavily weathered rainbow webbed beach chair with a square gold-foil frame and textured white
plastic armrests. Editable Blender art, previews and the rebuild scripts are in
[`assets/Art/`](assets/Art/README.md). Development and release builds include both GLBs and the custom texture
sets; gold foil is referenced from Core.

The chair has **1,028 visible triangles** (872 webbing/plastic +156 frame) and **96 picking triangles**,
down from 12,100 each. It uses simplified woven strips and four-sided frame beams with flat faces. Three external
256px maps add stronger grey/brown grime, faded color, dirty edges and pale fiber wear; the frame still samples the native wrinkled
foil atlas. Picking uses coarse seat/back/arm panels and frame envelopes rather than duplicating
every visible strand. Physical colliders, crew fit points, life support and saved identities are
unchanged. Visual and frame-time effects still need native acceptance.
The geometry-only GLB is 84,160 bytes, down from 2,063,596; its three mesh IDs and native XML bindings
are preserved, with no embedded images/materials duplicating the external maps.

Details: [library README](lib/README.md), [integration inventory](docs/scope/wing-walker.md),
[validation plan](docs/plans/WING_WALKER.md). Agent and developer documentation starts at
[docs/index.md](docs/index.md).

## Build and check (from the repository root)

```sh
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.Tests/WingWalker.Tests.csproj
python3 mods/wing-walker/tools/check-stage.py artifacts/stage/wing-walker
```

The Release build writes `artifacts/stage/wing-walker/` and `artifacts/dist/wing-walker-<version>.zip`.
Run `python3 mods/wing-walker/tools/check-chair-assets.py` or `check-cooler-assets.py` after rebuilding the
art (`--json` reports measurements). The native content checks (`tests/WingWalker.NativeTests`) need game-shipped dependencies
and run locally only; see their [README](tests/WingWalker.NativeTests/README.md).
