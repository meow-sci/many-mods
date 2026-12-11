# unscience

The Unscience entry module uses the [shared runtime bootstrap](../../shared/RuntimeBootstrap/README.md) for early default-context networking preload and one assembly/path/context report before submod construction. Networking incompatibility is reported without disabling unrelated submods. No scene-save IDs, payloads, ownership APIs or hooks change.

**unscience** is a Kitten Space Agency mod that lets you do ubsurd, silly things to KSA.

It breaks physics, moves things around, resizes things, makes noises, changes colors and textures, and much more.

I describe it as a *supermod* that includes a suite of *submods*, each one has a fun unique name tangentially related to what it does, usually from some kind of pop culture reference.

**You Didn't See Anything** keeps ImGui windows visible when **F2** hides the game UI. Enable it
in the toolbox, then optionally select **Detached OS windows only** and **Hide stock gauges**.
It also retains purr2d2's detached Saber, Furce and Kittens controls while keeping its attached HUD hidden.
It starts disabled; its flags travel with scene saves. Native viewport/input acceptance is pending.
[Controls and implementation](you-didnt-see-anything.lib/README.md).

DOH's **Smite / Smite All** now use [KSA's native kill input](docs/plans/DOH_NATIVE_KILL_5801.md),
replacing custom despawning. Native dispatch removes the kitten before the render list is rebuilt;
War Paint releases its private materials after death and preserves saved presets. The native cause
is **Abandoned** (custom reason strings are unsupported). Default offset remains **(1, 1, -2) m**.
The earlier [shutdown cleanup fix](docs/plans/DOH_DESPAWN_5801_FOLLOWUP.md) remains; native retesting is pending.
Its spawned-kitten table has **Name**, **Model** and red **Smite** actions, with full-width
**Smite All** below. **Spawn Kitten(s)** and **Spawn at...** share equal-width buttons; character
choices load once during initialization. Feedback uses KSA's logger instead of persistent
status/count labels. Scene-save behavior is unchanged.

DOH spawns now join the native kitten roster with an active EVA mission and launched status.
KSA maintains crew health/statistics, boarding, recovery and KIA history; older tracked DOH kittens
are repaired on restore and while live. [Native roster integration](docs/plans/DOH_ROSTER_INTEGRATION.md).

**War Paint** is the central kitten coloring submod. Create/select a named preset, preview its
material colors on all assigned kittens, save changes, and apply it to multiple EVA kittens.
The apply-all and per-material color pickers both support alpha editing and previews.
Confirmed preset deletion removes matching paint; red X buttons restore individual kittens.
Presets persist across scenes/restarts; DOH assigns them when spawning. Dialogs have explicit
padding and live name validation; the multi-kitten picker and material table are larger. Partial
material catalogs retry, and the preset combo supports clearing selection. War Paint owns the global
**Show visor glass** checkbox above Live War Paint; action feedback uses KSA's logger. Existing
visor saves and legacy kitten colors remain compatible.
[Controls and ownership](war-paint.lib/README.md) · [layout and native acceptance](docs/plans/WAR_PAINT_PRESET_EDITOR.md).

Humble Arteest's immediate white vessels on part-paint Enable remain unresolved; this is separate
from the working kitten coloring path. [Investigation](docs/plans/HUMBLE_ARTEEST_5801_PAINT_INVESTIGATION.md).

**Wing Walker** (External Seat and Standing Mount) is no longer part of unscience: it is now its own
mod, [`wing-walker`](../wing-walker/README.md), released as `wing-walker-1.N.0`. Install it next to
unscience to keep those parts; existing vessels keep working because the part IDs are unchanged.

**Iron Man** (EVA kitten flies as a rigid rocket; attachment anchors on the kitten) is no longer part
of unscience either: it is now its own mod, [`spacecat-spiff`](../spacecat-spiff/) (Spacecat Spiff).
Install it next to unscience to keep kittens' Iron Man anchors and attached parts when loading older saves.

**[Beverage Cooler](beverage-cooler/README.md)** adds a surface-mounted supplies cooler with Red and
Stainless Steel variants and a native **Actuate** lid control. Its 30 L native locker holds 12 meals
and 2 CO₂ scrubber canisters; find it under **Unscience Supplies**, **Life Support** or **Structural**.
Crew access follows native habitat passage rules. KSA saves the variant,
supplies and lid state. The asset-only feature has editable Blender art and no separate toolbox panel.
The lid mesh and finish mapping have been corrected; an in-game retest, collision and save/load
acceptance remain pending.
Runtime art now has **710 visible triangles**, **112 picking triangles** and nine **128px** maps.
Coarse body/lid picking proxies replace duplicated detailed geometry. These exported reductions
are verified; their effect on the reported FPS problem still needs an in-game frame-time comparison.
The cooler's tub and lid underside now use native Core gold foil. Corrected triangle winding and
closed lid edges address see-through surfaces; culling-aware ray tests protect the interior and underside.

# game compatibility

The current checkout targets **KSA 2026.11.25.5949**, upgraded from 2026.11.16.5901.
The whole solution and all 22 managed suites pass; native game acceptance remains pending.
This upgrade carries Unscience scene saves across KSA's new in-game star-system switching, compiles Pebbles
against the new clutter API (and makes it refuse collider-less replacements on bodies where KSA no
longer builds the mesh structure they need), and aligns Blinky's feed diagnostics with gas-generator
engines. A long-standing BYO Music vessel-audio bug is also fixed. Sidecar IDs and versions are
unchanged. See [KSA_5949_UPGRADE](docs/plans/KSA_5949_UPGRADE.md) and
[player compatibility](unscience/README.md#ksa-compatibility).

The previous (5901) upgrade fixed Blinky's engine/rocket compile, Pebbles viewport slots and the Crew Clock
under F2. [KSA_5901_UPGRADE](docs/plans/KSA_5901_UPGRADE.md).

The previous (5801) upgrade migrated the data-reference/key schema, fixed DOH material resolution and Vehicle Paint/native-highlight collisions,
preserved Pebbles curvature/terrain blending and updated Pyro for runtime SI atmospheres.
See [ISSUES.md](docs/ISSUES.md) for known gaps. Prior upgrade evidence: [5801](docs/plans/KSA_5801_UPGRADE.md),
[5707](docs/plans/KSA_5707_UPGRADE.md).

The October 25 startup follow-up fixes Full Canopy parsing of Windows shader line endings,
orders the shared physics handoff before existing call-wrapping transpilers, and reports complete
patch errors with a measured startup summary. The handoff serves welding, Dent Wizard, Godzilla
and scene saves. Disabling only purr2d2 on the original installed build removes the shared-hook
failures and restores welding. The updated build still needs testing with purr2d2 re-enabled.
See the [startup follow-up](docs/plans/KSA_5638_UPGRADE.md#startup-follow-up-2026-10-25).

The Purr2D2 source audit also adds a companion deferred-load cleanup correction and same-kitten
input ownership: Purr2D2 cancels somersaults before changing a
vessel-mode worker. The paired source tests are separate from native co-loaded acceptance.

Kitchen Sink includes **Unlock IVA Camera**: enter IVA, enable the toggle, and use free cam
movement while retaining IVA interiors, lighting and configured ray tracing. Turning it off or
using **Return to Seat** restores the seated camera. Speed and the unlocked view are scene-saved.
See [Kitchen Sink controls](kitchen-sink/README.md#unlock-iva-camera).

Kitchen Sink also offers **See Inside Capsule (Experimental)**, off by default: it hides the
stock medium capsule's two opaque window surfaces and reveals its existing IVA cabin/glass.
The switch is scene-saved and reversible; native visual acceptance is pending. See
[the experiment](kitchen-sink/README.md#capsule-glass-experiment).

Forced IVA visibility requires **Always Render IVA Interiors** or **See Inside Capsule
(Experimental)** in both flight and the vehicle editor. Entering the editor never forces interiors;
with both switches off, native visibility applies. Both switches retain their scene-save behavior.

DOH's spawn controls include an editable vehicle name / batch prefix, initially `Kitten_doh_`.
Available single names are used exactly; occupied names automatically advance above the highest
existing suffix. Batches and blank-input automatic names also continue above native scene/roster
numbers, including after save/load. The input is scene-saved; numbering is derived from KSA's
current names. **Spawn at...**, to the right of **Spawn Kitten(s)**, places one kitten by clicking
ground or a vessel part. Its green/red capsule preview checks clearance; Esc/right-click cancels.
The native-created kitten's collider/centre of mass determine its pose, and moving surfaces supply
its initial velocity. Scene replacement cancels pending input; completed spawns use native saves
and unchanged DOH tracking. See [DOH usage](doh/README.md#usage).

Kitten Animations keeps holds and animation settings independently for each EVA kitten, even after
switching control or the camera to another vessel. Select a kitten in the panel to edit or clear
its holds. Scene saves restore all configured kittens. See [Kitten Animations](kitten-animations/README.md).

# build and releases

unscience lives in the [many-mods](../../AGENTS.md) monorepo as `mods/unscience`. Build it from the repository root
with `dotnet build mods/unscience/Unscience.slnx -c Release`; that alone produces the installable folder
`artifacts/stage/unscience/` and `artifacts/dist/unscience-<version>.zip`. Releases are tagged
`unscience-2.<run>.0` (betas `-beta`); the old repository's releases were `v1.<run>.0`. The release process is
repository-wide: [docs/releases.md](../../docs/releases.md). Projects, payload and checks:
[docs/overview.md](docs/overview.md); all mod documentation: [docs/index.md](docs/index.md).

# media

![icon](docs/media/icon_full.webp)

![thug-life](docs/media/thug-life_01_sm.webp)

![garrys-torch](docs/media/garrys-torch_01_sm.webp)

![zippo](docs/media/zippo_01_sm.webp)

![godzilla 01](docs/media/godzilla_01_sm.webp)

![godzilla 02](docs/media/godzilla_02_sm.webp)

![free-fallin](docs/media/free-fallin_01_sm.webp)




