---
type: Design
title: "Sky Fawkes design"
description: "The specification the code follows - what is drawn, frame flow, the entry model, the gas solver and its boxes, runtime, renderer, source map, verification without the game, and what has and has not been run in the game."
tags: [design, specification, plasma, shaders, compute, volumetric, rendering, entry-model]
resource: ../src/
status: stable
---

# Sky Fawkes design

Sky Fawkes draws atmospheric-entry plasma for Kitten Space Agency (KSA) vessels: a glowing shock layer, a trail,
streamers and sparks torn off the hull and a hot hull, all driven by the atmosphere the vessel is actually flying
through. The plasma is a volume: every glowing craft has a box of cells in which the GPU solves the flow of the gas
round the craft's own parts, and each view marches through it. Its mod id is `sky-fawkes`; its assembly and namespace
are `SkyFawkes`, and its commands on the test bridge start with `skyfawkes.`.

Background research, with sources, is in `docs/research/`; where it describes the mesh renderer that came before this
one it is history. How this design was arrived at, with its measurements, is in
[experiments/gpu-volumetric.md](experiments/gpu-volumetric.md). What real entries look like, measured from two
recordings, is in [reference/reentry-footage.md](reference/reentry-footage.md).

## 1. Rules

- It has to look right and be cheap; it need not be accurate. The CPU does a few dozen floating-point operations a
  craft and frame. Everything that depends on the craft's shape happens on the GPU, and nothing is read back.
- It works on every craft that glows, pieces that break off included, not only on the one being flown.
- Everything is original work: code, shaders and assets are written for this mod.
- Code under `src/Core/` is plain .NET (BCL and `System.Numerics` only). It never references `KSA`, `Brutal.*`,
  `StarMap` or `HarmonyLib`, because the check project compiles it without the game.
- Hooks are Harmony prefixes and postfixes only, never transpilers. Every hook body is wrapped in `try`/`catch`; an
  exception never reaches the game loop. The first failure on the GPU's side latches the effect off and is logged
  once; a recompiled shader gives it another try.
- What has been run inside the game, and what has not, is in section 9.

## 2. What is drawn

| Part | How | Where |
| --- | --- | --- |
| Shock layer | The hot, dense gas the solver piles up where the craft meets the air. White-hot at its core, the gas's colour toward its edge | `Glow.frag` |
| Trail | Gas that was ionised at the hull, still glowing as the flow carries it back, broken into filaments by noise. Behind the box it runs on downstream as long as the trail setting says | `Glow.frag` |
| Hull glow | The scene's surfaces inside the box, tinted where the hot layer presses on them | `Glow.frag` |
| Streamers | Soft round strands that leave the craft where the gas does, follow it round the craft and run far back along the trail | `Streamer.vert/.frag` |
| Sparks | Burning specks shed from the hottest parts | `Spark.vert/.frag` |
| Glare | A soft shine round the hot side of a craft far away | first instance of the sparks |

The flow is solved until it is steady and then left alone; everything that moves after that is noise carried along by
the *phase*, a distance in body radii (5.2). So a craft that holds its attitude costs nothing to solve.

### 2.1 What makes it look the way it does

- **The layer sits where the craft meets the air.** Its glow is `T^4 * p^2 * mix(0.25, 1, s)`, with `T` the
  temperature over the stagnation temperature, `p` the pressure over the flight's own and `s` the afterglow. The
  pressure falls with the square of the angle, so flanks that lie along the flow hardly glow.
- **The outer edge is soft.** Gas lights up at a finite rate (`IONISING`), so what skims the outer shock hardly does,
  and thin glow fades faster than its depth (`THIN_GLOW`): the depth of a round body of gas grows steeply from its
  edge, which would end the glow in a line.
- **No steps from the cells.** A hull at an angle to the cells is a staircase. The field that is drawn is the mean of the
  27 cells round each cell, the nearer the more, over gas cells only.
- **The layer runs into the trail without a seam.** Trail gas takes the layer's colour while it is nearly as hot. The
  plume round the streamers is there from the craft's edge on: at once as wide as the gap to the next streamer, in the
  layer's colour and brighter for the first half radius, cooling evenly all round the craft.
- **A strand has no place where it begins.** Its light is there from the craft's edge on, spread 2.6 times as wide as
  the strand and as much fainter, in the plume's colour, and draws together into the strand over its own distance, 2
  to 6 thicknesses of the craft (`ROOT_WIDE` in `Streamer.vert`, `Forming` in `Glow.glsl`). A short one never gets there and stays a swell in the
  plume. While it forms it hides nothing (`Streamer.frag`), or all of them together would veil the hot layer at the
  craft's edge. And it has its light only where the gas is: so wide, it is wider than the hot gas is thick where
  it leaves the craft, and its outer half glowed in the clean air ahead of and beside the bow, a faint smudge reaching a
  third of a hull radius past the bow's outline. Until a strand has formed, a pixel of it goes by the glow the field
  holds at the place on its ray nearest to the strand, read from the field at half its cells across, which is soft
  (`IN_GAS` in `Streamer.frag`); behind the box by the box's last cells. The gas ends steeply, so the threshold is
  low and a strand inside the gas is whole. Before, a strand was pinched to a fifth of its width at its root and came up to full light over as
  little as half a radius: a blunt bright tongue on the plume, several at once seen from behind and beside the craft.
  So wide and soft, the forming part is drawn with the plume at half resolution and goes over to the strand's own
  layer between 0.35 and 0.85 of the way (`HANDED` in both streamer shaders): at full resolution it covered the most
  pixels where all the strands lie over one another.
- **A strand is never a beam.** From inside the trail single strands pass a few metres from the camera, where one
  filled a twentieth of the view: a straight bar of light with sides, alone beside the plume. A strand nearer than 5
  body radii (`NEAR_FAR`) whose formed half-width is over 2.2% of the view's height (`NEAR_WIDE`) spreads out by how
  far it is past both (to the power `NEAR_SPREAD`) and is fainter by as much: the same light over more of the view.
  It is never spread to more than a quarter of its distance from the camera (`NEAR_ROOM`), and fades out by the
  camera where the unspread one did: nothing of a strand is drawn within its own width of the camera, so a wider
  one would be gone from the view with its light. The trail seen from inside is as bright as before the rule, to
  within 4% of the whole picture at 2.5, 4.5 and 7 radii behind the craft and along a pass from 3 to 6.3. Such a
  strand is drawn with fewer pixels, in a layer of its own after the plume's (`NEAR_HANDED`, `CloseLayer`): at
  full resolution the strands by the camera were most of what the view from inside cost, and in the plume's own
  layer, where the pieces drawn later hide those before and nothing is drawn within the plume's width of the
  camera, a tenth of the picture's light was lost. From outside no strand is that near, and the cabin view is left
  as it was.
- **From ahead the heat shield has no rim.** Over Triton and Earth the white face ended in a line at the hull's
  outline, with dimmer, redder gas beside it. That was not the face: the streamers lie behind the hot gas that leaves
  the craft's edge, are drawn after it and hid it up to the outline; they lay over the face as a veil as well. With
  the camera within 23 degrees of straight ahead of the craft (`CameraAhead` in `Glow.glsl`; nothing from 46 degrees
  on), a streamer is left out over the first 1.5 body radii from its root and is whole again by 4.5
  (`AHEAD_ROOT` in `Streamer.frag`). Without them the gas beside the hull is brighter than the band the face is held
  to (above): a white middle, a darker band and a circle at the outline where the brighter gas began. So from there
  the gas of rays that pass the hull is held to `FACE_GLOW` as well: the brightness falls from the middle of the
  face outward and across the outline, on a pale world and on a coloured one. From the side and from behind nothing
  changes.
- **From ahead the gas has no streaks.** The noise that breaks the gas up is drawn out along the flow. From the side a ray
  passes through many of its streaks and they even out into flames; from ahead it runs along a single one all the way,
  and perspective drew them as a comb of hard rays round the hull. So with the camera ahead of the craft
  (`CameraAhead`: all of it within 23 degrees, none from 46 on) they give way to banks of gas about a body radius wide
  (`BANKS`, `BANK_DEPTH` in `Glow.frag`) with the streaks' own mean, 1.86 at the hull and 1.32 at the end of the trail,
  so neither the brightness nor the outline changes. The views from inside the trail and from the cabin keep the streaks.
- **Streamers go where the gas goes.** `GasStreams.comp` starts at hull points that meet the airflow, at random depths
  of the hot layer, and follows the gas along the hull until its pressure has dropped to 0.4 of the highest on the way:
  the rim of a heat shield, the edge of a booster or of a torn-off part. That is where a streamer begins; its path goes on
  through the solved velocities for a box's length (24 places), out with the glow's edge and in again. Nothing starts on
  the lee side. Right at the edge the path may go off steeply, two places later at 45 degrees to the flow at most, or
  strands off something as small as a helmet would run out through its shock. `Streamer.vert` draws a smooth curve through the places, narrows a compact craft's streamers to 0.55 of
  their width over the next nine body radii, as the box ends before the wake's neck, and straightens them after it.
- **One flame that splits.** Up to where the strands have formed the streamers are one flame: the plume's wisps come in
  over the first 5 thicknesses of the craft (`ONE_FLAME` in `Streamer.frag`). With the strands formed by 3 and the wisps
  there from the start, the trail looked combed from the craft's edge on, unlike the plasma it leaves.
- **The streamers of a long craft stay behind it.** The shock of a craft much longer across the flow than it is thick
  stands far off, and the gas goes round it well outside the outline. Streamers on those paths bulged out past the edges
  of the giant robot and of boosters side-on, and the draw-in to the neck of the wake left them alone, since it is for
  roots near the axis. `Longer` in `Glow.glsl` says how long a craft is by body radius over largest radius: 0 for a
  round one (the capsule's 0.89), 1 from 0.74 down. By that much `Streamer.vert` takes a path back to where it last was
  by the hull (`TUCKED`; `GasStreams.comp` keeps that place in the w of the path's second to fourth points), draws it in
  a further 0.3 behind the craft (`DRAWN_IN`), and leaves out a streamer whose path had gone more than about a thickness
  from any hull (`STRAYED`), which would begin in clean air. `Glow.frag` drops the thin outer gas of such a craft's
  trail, or it would stay beside the streamers as a haze. A round craft keeps its paths.
- **Streamers and sparks are round, not flat.** Each straight piece of a streamer, and each spark, is a soft tube of
  gas, densest along its middle. Its quad only has to cover it on the screen; the fragment works out how much of the
  gas the pixel's ray goes through, in closed form (`Tube.glsl`). Ribbons turned to the camera cannot be seen along
  their length: which way is "across" swings round between two neighbouring places, and a wide ribbon folds into
  straight-edged shards. That is the view from inside the wake and from ahead. The shares neighbouring pieces have in
  a ray add up to one, and each piece is laid over by the share of the whole it covers, so no joint shows, neither as
  a gap nor as a dark or bright bar. Near the camera and at surfaces the gas fades in over its own thickness. A spark
  is widest and brightest at its head and drawn out to a fine tail, and never wider than 0.2% of the view's height:
  one that passes right before a camera inside the trail stays a slim streak.
- **Few thick streamers, not many thin ones.** A streamer is wide where it leaves the craft and narrows evenly to a tenth
  at its end (`streamerTaper` is the power of that). It opens over the first 0.9 body radii, while it fades in: one
  as wide as that runs into itself round the bend at the edge. With fewer of them (the count setting) each is wider and
  brighter by the root of it, so that together they fill the same volume with the same light; the width setting does
  not keep to that. A long craft side-on gets narrower ones and as many more (`PlasmaFrame.Slenderness`): its frontal
  area says nothing of how thick it is. The strands within a streamer are sized by the craft, not by the streamer.
- **No two sides alike.** Evenly random streamers round an axis look like a machined part. `streamerVariation` (0 for
  that) spreads their widths, lengths and brightness, and lets slow noise, read at the root's place round the axis,
  make clusters and let one side lead for some seconds; further back the same kind of noise sways them all together.
  It moves neighbours apart only a little: pushed far apart they read as so many separate tails. The noise that sets a
  side's brightness is taken less its value across the axis, or the whole trail would go dim at times. Its rates are
  powers of two, as the phase repeats after 32768.
- **A plume with bright strands in it, not separate tails.** Round each streamer a soft glow spreads out on its way
  back, to about half a body radius at first and a whole one far back, and runs into the next one's, so there is no
  dark between them and the plume has the outline of the whole bundle (`plumeGlow`; 0 for strands alone). It is as
  bright as the mean streamer and thinner by as much as it is wider. From 4 to 14 radii back it gets brighter and the
  strands fainter: the few that run that far stay a body radius apart, and that part of the trail is most of what is
  seen of a craft at 10 to 50 radii. Its wisps are read at the root's place plus the offset across, so neighbours show
  the same ones and they run along the flow.
- **Streamers start by the craft's thickness.** The distance over which one fades in, opens and spreads is in body
  radii times `Slenderness`. For the launcher side-on the body radius is 22 m and the hull a few metres thick: without
  that its streamers came up far below the hull, cut off from the glow they leave.
- **Deep gas rolls off** toward `MOST_GLOW` instead of burning out, and keeps its hue.
- **Glow and opacity are apart.** What the gas hides of the scene is a depth of its own (`clear`), so a trail can be made
  to cover clouds without getting brighter.
- **The same picture at every distance.** See 2.2.

### 2.2 Near and far (`DetailPlanner`, `FarLook`)

A craft looks the same from near, from some way off and from far: its picture only gets smaller. So nothing that shapes
it goes by its size on the screen while it can be made out, which is a body radius of 3 pixels or more:

- Its gas is solved in the same box (5.1). A coarser box has another flow, and the streamers' paths are stepped in cells,
  so they turned back later and the trail bulged.
- It has the same streamers and sparks, down to a body radius of 6 pixels. A strand or a spark finer than a pixel is
  drawn a pixel wide and dimmer by as much, which is the light it gives when a near picture is made smaller.
- The formed strands are always drawn at full resolution, whatever the size (but those spread out beside the camera,
  2.1), and the plume round them at half of it. Only for a craft the camera is close to does the plume go to a quarter
  (6): there it is many of the larger pixels wide.
- Brightness does not go by distance either, up to where the craft would be lost.

What gets less with distance is the drawing: fewer pixels, and fewer steps through the box. A ray's time goes by
the steps it takes one after the other, each a read from a box too large for the card's cache, whatever the number of
pixels: a craft of a few pixels took as long as a near one, and longer than with the small box it had before. So where
a cell is finer than a pixel of the half-resolution picture the march steps by that pixel, not by the cell
(`DetailPlanner.Stride`, at most 8 times as far): 1.45 cells for the capsule at 12 radii, 4.8 at 40. Near, where the
pixels are finer than the cells, nothing changes. Pictures held still stayed the same to within 8 of 255 a pixel at 12
radii and, but for a few dozen pixels (22 at most), at 40.

A step of several cells reads one place in what it passes over, from a texture too large for the card's cache. So
the box keeps its field at half and at a quarter of the cells across as well (`GasBricks.comp` writes them with the
blocks, the mean of the cells that hold gas), and the march reads the half-size copy once its cells are no larger than
a pixel of the march, a body radius of 24 pixels for the capsule, and the quarter-size one from 12
(`DetailPlanner.Copies`, `Gas` in `Glow.frag`). Each comes in over the tenth of the way before that, read together
with the one before, so nothing changes at one distance. The gas is still solved in the full box, and what the layer
does to the hull is read from the full field at every distance: the heat shield of a far craft is graded as a near
one's. `DetailPlanner.CopyPixels` is how large a copy's cell may be in pixels of the march. At 1.45 the capsule at 12
radii is drawn from the half-size copy already, which took 0.15 ms from the side instead of 0.23 and 0.43 instead of
0.47 from behind; the streaks on its hull were a little softer when enlarged eight times, so it is left at 1.

**What is aliasing at 40 radii and what is not.** There a body radius is 10 pixels. Seen enlarged, the hull's outline
has steps: they are one pixel high, the hull's own outline in the picture, which the glow keeps to (6), and half as
large in a picture rendered at twice the size. The checked pattern on the heat shield was real. The march runs at half
resolution, and each of its pixels took the scene's depth from one of the view's pixels on a diagonal, the other one
in the next pixel. On a shield seen at an angle that is half a pixel before or behind the hull by turns, and the hot
layer there is thinner than a pixel so far away: a ray had it or had not. A pixel of the march now takes the mean of
the two depths when they lie on one surface (within 2%), which is the depth at its own middle. And a step is no
longer than a cell of the quarter-size copy, 4 cells, once that is read (`DetailPlanner.Step`): longer ones hit or
missed the layer from pixel to pixel. From 5 cells a pixel on, a body radius under 10 pixels for the capsule, the
step grows back to the full one at 8: a shield of a few pixels shows no pattern, and the steps are all such a craft
costs.

From far a glow that thins out to a pixel would be lost among the stars, while a real entry is seen as a bright streak.
So a far craft is drawn brighter by a boost of `(1 + (d / start)^4)^(0.7 * strength / 4)`, at most 40, with `d` the
distance in body radii at which a view of 60 degrees would show the craft this large (so a zoomed-in camera counts as a
near one) and `start` the setting times 8 (`FarLook.StartRadii`), 120 by default: a body radius of 0.7% of the
view's height, 8 pixels of 1080. The setting kept its default of 15 and its saved values. The boost is not a factor on
the radiance, which burned the head out to a white disc and washed the trail out: `Lifted` (`Glow.glsl`) scales the
finished colour by `1 + (boost - 1) * 0.5 / (0.5 + peak)`, so faint gas gets all of it, bright gas almost none, and the
hue stays. From a boost of 1.5 the streamers get longer by the power 0.8 of what is above that, their waves longer with
them. From about 2% of the view's height down the glare comes in (`Spark.vert`): round the middle of the hottest gas on
the hull (found from 16 points of it, as each is a slow read), falling off all the way from there, and hidden by the hull where that is in front. Its peak is held down while
the craft can be made out, as anything far above white is a flat disc with an edge however soft its falloff; below
about 0.7% of the height it gathers into a point of light. It all follows the size in the view, which changes smoothly.
Below 0.5 pixels the glow fades, and under 0.2 (`DetailPlanner.LeastPixels`) the craft has no box.

### 2.3 Shader files

Entry stages are `Assets/Shaders/*.comp|vert|frag`, declared in `Assets/sky-fawkes.xml`; shared GLSL is in
`Assets/Shaders/Content/SkyFawkes/`. In the order they run:

| Stage | Does |
| --- | --- |
| `GasNoise.comp` | Once: the block of tiling noise |
| `GasSeed.comp` | A new or moved box: undisturbed air, or the gas of another box where the two overlap |
| `GasTurn.comp` | The gas of a craft that turned, from its old box to its new one |
| `GasPick.comp`, `GasEmitters.comp` | A new shape: 512 points on the hull, in assembly axes |
| `GasSolid.comp`, `GasWalls.comp` | Which cells the craft fills, and for each cell which neighbours are walls |
| `GasStep.comp` | One step of the solver |
| `GasStreams.comp` | The paths of the streamers, whenever the gas was solved |
| `GasField.comp`, `GasBricks.comp` | What the drawing samples; the maximum over 4x4x4 cells for skipping empty air, and the field at half and a quarter of its cells for a craft far away |
| `Glow.vert/.frag` | Marches a craft's box at half resolution |
| `Streamer.*` (plume only) | The wide glow round the streamers of a craft large on the screen, into the same target |
| `GlowJoin.vert/.frag` | Lays that over the view |
| `Streamer.*`, `Spark.*` | Strands and specks at full resolution, through `Tube.glsl` |

`GasPush`, `CraftDraw` and `DrawPush` (`src/Rendering/GasPush.cs`) mirror blocks in the shared GLSL;
`tools/check_shaders.py` compares them member by member and in the compiled code.

## 3. Frame flow

All on the main thread, in the order of a frame:

| Hook | The mod's part |
| --- | --- |
| `AerodynamicEffectsRenderer.GatherVoxelSources()` postfix | `Gather`: collects the part meshes of craft whose shape changed |
| `AeroVoxelSourceGatherer.Gather(...)` postfix | Within `Gather` only: adds the kittens on the craft's seats (`CrewShapes`). The game's own collections are left alone |
| `Program.OnFrameEditor(double)` postfix | The frame hook: samples every vehicle's flight, evaluates the entry model, submits what glows, then `Plan` gives each craft the size of its box |
| `Program.UpdateRenderingResources(int)` prefix | Point lights |
| `PlanetRenderer.OnPreRender(ReadOnlySpan<IViewport>, CommandBuffer, int)` postfix | `Compute` records the mod's voxels and solver outside any pass, before the game's voxelization and the first view |
| `PartModelGlass.Shared.WriteCommandsColor(...)` prefix | The main view from inside a craft |
| `SuperMeshRenderSystem.RenderTranslucencyPass(...)` postfix | Every other view |
| `Program.Dispose()` prefix | Waits for the device and frees everything |

The mod owns its voxelizers and needs no output from the game's voxelization. In 6121 the next call after
`PlanetRenderer.OnPreRender` is a one-line wrapper, `AerodynamicEffectsRenderer.Voxelize`. If another mod patches
`Program.RenderGame` first, the JIT can inline that wrapper before our hooks are installed. A postfix there then
installs successfully but never runs. See the [Webcast Telemetry Overlay check](game-tests.md#webcast-telemetry-overlay).

The frame hook meets every vehicle of the star system, so its tests are ordered for those that will not glow: one that
is not flown, has no effect and touches the ground or is outside an atmosphere returns before anything is sampled. With
nothing submitted the other hooks return at their first test. `hook-cost.json` holds both to their cost.

**From the cabin** (`ViewportEx.RendersInterior()`) the plasma is drawn before the window glass, which writes depth and
blends: so it shows through the window, dimmed as the stars are, and never over the walls, whose depth ends each ray.
Seen from outside it lies in front of the glass and is drawn after the translucency pass.

### 3.1 In the game's profiler

View > Profiler has rows of the mod's (`src/Rendering/GameProfiler.cs`). On the main thread `SkyFawkes.Frame`,
`SkyFawkes.Gas`, `SkyFawkes.Lights` and `SkyFawkes.Draw`; on the GPU `Sky Fawkes Voxels`, `Sky Fawkes Gas`,
`Sky Fawkes Glow` and `Sky Fawkes Streamers`. The game's profiler throws at the end of its frame when a zone is left
open, so every zone is closed in a `finally`, and a zone it refuses switches the rows off for the session. It records
only while its window is open, or while a test asks (`skyfawkes.gas {"profile": true}`); otherwise a hook reads one flag.
`skyfawkes.state` and `skyfawkes.gas` report the rows as `gameProfiler`.

## 4. Entry model (`src/Core/Physics`, pure)

The physics comes from `research/entry-physics.md`; section numbers below refer to it. Its central point: plasma
visibility is not a heating threshold. It is set by the shock-layer temperature, the emitting column and the
composition, so a 3 km/s flight is hot but dark, and a gas giant stays dark until about 20 km/s.

### 4.1 Inputs

- **Free stream**: density, pressure, temperature, speed of sound, air-relative speed.
- **Atmosphere**: mixture id and components as (chemical formula, mole fraction). The ten species the game ships
  are N2, O2, Ar, CO2, SO2, H2O, CO, H2, He and CH4; the model also knows NH3, Ne, Kr and Xe, and has a fallback
  for anything else (molar mass from parsing the formula).
- **Shock gas**: an `IShockGas` giving the equilibrium post-shock temperature and density for a stagnation
  enthalpy and pressure, and the frozen enthalpy at a temperature. At runtime it wraps the game's own
  per-atmosphere equilibrium table (`AtmosphericMixture.ComputeEquilibriumState`, built by the developers with
  CEA and Saha solvers). `StaircaseShockGas` is the pure fallback (research section 3.1 and 3.2) used by checks,
  previews, and whenever the game call fails.
- **Body**: effective nose radius and body radius, from the craft's shape (4.4).

### 4.2 Per-atmosphere constants (built once per mixture, cached by id)

Mean molar mass, mass fractions, Sutton-Graves constant from the mixture rule `1/K² = Σ c_i/K_i²` (research 1.1,
with the Lennard-Jones and √M fallbacks), frozen `c_p`, collision diameter, the species' dissociation steps and
emission modes (research 3.1 and 5.4).

### 4.3 Per frame

1. Post-shock pressure `p_s = p + ρV²` and stagnation enthalpy `h0 = h(T∞) + V²/2`.
2. `T_s` and `ε = ρ∞/ρ_s` from the shock gas. No plasma maths runs below Mach 2.5 or when `T_s` < 2000 K.
3. Dissociation progress of every parent species at (`T_s`, `p_s`) from the logistic forms of research 3.1/5.4;
   they gate the emission modes (molecular bands die as the molecule dissociates, atomic lines need atoms, CN and
   C2 need carbon and nitrogen from two parents).
4. Emission sum `S = Σ x·η·gate·exp(−θ/T_s)` and its tint (intensity-weighted mode tints, blended toward the
   blackbody colour of `T_s` above 9000 K).
5. Brightness `L = log10(ρ·R_n/M̄ · S)`, `B = saturate((L − L0)/(L1 − L0))` with `L0 = −12.5`, `L1 = −5.0`.
   B is deliberately logarithmic: the physical range spans seven decades.
6. Convective heating `q_c = k·sqrt(ρ/R_n)·V³·max(0, 1 − c_p·T_w/(V²/2 + c_p·T∞))`.
7. Wall temperature: `T_eq = min((q_c/(0.85·σ))^¼, T_s, 3800 K)`, approached with a time constant (8 s heating,
   14 s cooling, in simulation time) kept in the vehicle's effect state.
8. Shock standoff `Δ = 0.78·ε·R_n`; mean free path `λ = M̄/(√2·π·d²·N_A·ρ)`; rarefaction `3λ/(Δ + 3λ)`.

`EntryModel.Evaluate` returns these as an `EntryState` (also shown in the settings window's diagnostics).

Three points go beyond the research notes:

- **Trace carbon.** The carbon radicals (CH, CN, C2) are scaled by `x_C³/(x_C³ + 0.015³)`, with `x_C` the carbon
  atoms per molecule of mixture. Without it the game's 420 ppm of CO2 turns Earth entries CN-violet and a few
  tenths of a percent of methane makes the gas giants glow at 15 km/s; real trace radicals radiate far below
  equilibrium. Titan (5.7 % methane), Mars and Venus are unaffected.
- **Density ratio.** The shock gas gives a density at the stagnation pressure; `ε` then comes from the momentum
  quadratic of research 3.2, which matters below about 3 km/s.
- **Below Mach 2.5** the shock gas is not consulted: the shock temperature is the frozen total temperature, so a
  slow, hot vehicle can still show hull glow without plasma.

### 4.4 Look mapping (`PlasmaLookSolver`, pure)

Turns an `EntryState`, the craft's shape and the look settings into a `PlasmaFrame`. The constants are in `LookTuning`.

| Output | Rule |
| --- | --- |
| Shock radiance | `tint * 12 * B^1.2 * intensity` (0.76 at B 0.1, 4.2 at B 0.42, 9.2 at B 0.8), at the saturation setting |
| Wake radiance | `mix(tint, afterglow, 0.55 * mix(0.25, 1, dense)) * 16 * B^1.2 * intensity`, with `dense = saturate((log10 rho + 5.5) / 2)`: the afterglow needs collisions, so in thin air the trail keeps the layer's colour. The afterglow is the composition's low-excitation colour (air: orange; CO2: blue; N2 + CH4: red-violet; H2: pink) plus an orange soot term that grows with the wall's temperature |
| Hull radiance | Blackbody colour of the wall times its luminance, compressed above 1, times the hull-glow setting |
| Trail length | `sqrt(major * minor) * (6 + 34 B) * (1 + 0.8 saturate((V - 9000) / 5000)) * trail setting` |
| Streamer length | The same without the trail setting, times 0.85 and the streamer-length setting |
| Streak contrast | `mix(0.45, 0.9, dense) * (1 - 0.7 rarefaction)`, then by the streakiness setting: 0 an even glow, 2 full contrast |
| Raggedness | `mix(0.45, 0.25, rarefaction)` |
| Spark rate | `smoothstep(700 K, 1800 K, T_w) * smoothstep(0, 3 kPa, rho V^2 / 2) * (1 - smoothstep(0.1, 0.5, rarefaction)) * sparks setting`, 0 to 10, coming in with the plasma. Above 1 the number drawn grows with it, to at most 2048 |
| Scroll rate | `6 + 42 smoothstep(0.05, 0.25, B) + 48 B` body radii a second, times the speed setting: the pace of all motion |
| Light | The peak of the gas's own shock radiance times the light setting |
| Visible | B > 0.004, or hull radiance above 0.01 |

The shape is the craft's bounding box as the airflow meets it (`CraftShape`). The nose radius is
`R * clamp((1.5 * bluntness)^2.4, 0.08, 3)`. The glow given off a cell is divided by the body's radius in cells, so it
looks the same whatever the size of craft and box.

### 4.5 Expected looks (acceptance targets for the checks)

| Case | Expectation |
| --- | --- |
| Earth, 7.5 km/s at 70 km, R_n 1 m | B ≈ 0.4, pink to orange-pink, hull about 1900 K |
| Earth, 7.4 km/s at 100 km, R_n 4.5 m | Onset: B ≈ 0.01, diffuse |
| Earth, 10.5 km/s at 60 km (lunar return) | B ≈ 0.8, lavender-white |
| Earth, 2 km/s anywhere; 3 km/s at 40 km | No plasma; at 3 km/s a dull-orange nose once the wall has heated |
| Mars, 5.5 km/s at 30 km | B ≈ 0.4, blue |
| Titan, 5.1 km/s | B ≈ 0.8, violet (CN) |
| Jupiter, 15 km/s | Dark |
| Jupiter, 39 to 47 km/s | Saturated, magenta-white to blue-white |

## 5. Runtime (`src/Runtime`, `src/Mod.cs`)

### 5.1 The gas of a craft

**The box** (`GasPlacement`, `GasBox`). N x N x 2N cells aligned with the airflow, 2.6 times the craft's width, with
free air ahead and at least as much wake as craft. A cell holds density, velocity, temperature and afterglow, twice
(16 bytes each); with the field, its two smaller copies (2.2) and the walls, N of 96 takes 76 MB of GPU memory, 32
takes 2.8 MB.

**Its size** (`DetailPlanner`). N is one of 32, 48, 64, 96, 128. A craft gets the quality's largest (times the
`detail` setting) at every distance at which it can be made out, a body radius of 3 pixels or more, so that it looks
the same from anywhere (2.2) and moving the camera never solves its gas again. Below that it is a streak and gets the
smallest box, and the full one again from 4.2 pixels, so that it does not switch back and forth at the edge. All boxes
together fit the quality's budget, the largest craft on the screen first; one that does not fit steps down. Solving
costs the fourth power of N, so the smallest box is nearly free: up to 64 craft each get one. Out of sight a craft
counts at a quarter.

| Quality | Largest N | Voxels | Budget (boxes of 96) | Sparks | Streamers | March step, most steps |
| --- | --- | --- | --- | --- | --- | --- |
| Low | 64 | 64 | 0.4 | 48 | 56 | 1.6 cells, 64 |
| Medium | 96 | 96 | 2 | 96 | 72 | 1.2, 128 |
| High | 128 | 128 | 6 | 192 | 96 | 1, 192 |

**Where its gas comes from.** A new box takes over the gas of the craft's old box; a craft that just appeared takes it
from the glowing craft whose box it lies in, so a piece that breaks off is at once inside the gas it was in; otherwise it
starts in undisturbed air. At most four boxes are made in a frame.

**Its shape** (`GasVoxels`). The game's `AeroVoxelizer`, in two instances of the mod's own: a fine one for at most 16
craft with boxes of 64 cells and more, a coarse one (48 voxels) for the rest. It voxelizes the *part meshes*: the game
scales a part's colliders by its largest axis, which gives stretched parts large invisible discs. Since KSA 6100 the game
takes the colliders of a part that has no mesh: of the stock parts only a kitten's backpack, so a kitten on EVA in an
entry has gas of its own. The game also keeps one empty cell on every side of the grid; the mod asks for two cells more
than the numbers above, so that the craft itself still gets them (at 128, the game's limit, it gets 126), and takes the
margin off again when it measures the craft and when it numbers the surface voxels that strands start from
(`VOXEL_MARGIN`). A craft is collected
again when the game rebuilds its aero mesh, and otherwise every half second or more, one craft a frame, so that moving
parts are followed. A cell less than 60% open is solid.

A craft's size comes from these voxels, and its size on the screen decides which of the two instances it is in. So it
keeps its last measured box while it changes from one to the other (`CraftGas.TryGetBounds`). It used to go back to the
game's bounding box for those frames, half as large again for the launcher: at some attitudes and distances each change
then called for the other one, two or three times a second, and the trail's size jumped with it (`steady-shape`).

**The kittens** (`CrewShapes`). A kitten on a seat is an animated character and no part model, so the game's gatherer
passes it over, and one that rides outside (Wing Walker's External Seat and Standing Mount) would have the gas flow
through it. It is given twenty balls, the game's `SphereLowPoly` mesh, round its bones in the pose it is drawn in: the
helmet 0.34 m, the body 0.17, the limbs 0.07 to 0.11. The pose is taken anew when a bone has moved 8 cm, so breathing
and looking about leave the gas asleep. A kitten in a cabin gets them too and changes nothing, inside a closed hull. The
seat itself is a part model like any other, whether or not it has a collider. `skyfawkes.gas {"crew": false}` leaves
the kittens out, for a comparison.

**A craft that turns** (`Haste`, `GasTurn`). In flight the gas passes the craft in a thousandth of a second, so it
always has the shape that belongs to the attitude of the moment. The solver's gas needs a second to cross its box, and
the ends of a booster that tumbles at 2.5 rad/s swing faster than that: the hot layer stayed in the air where the hull
had been, and the side that met the air was dark. Four things keep it on the hull:

- *Pace.* From 0.5 rad/s against the airflow on, the gas is solved faster in step with the turn, up to 8 times, which
  keeps it about four times as fast as the ends of the hull. The pace follows a faster turn in 0.15 s and a slower one
  in 2 s, because a tumble speeds up and slows down against the airflow twice a turn.
- *A coarser box pays for it.* `DetailPlanner.Hurried` gives the largest box that costs little more than the full one
  at the usual pace: 64 cells in place of 96 at 2.5 rad/s. It shows a slightly thicker layer, and changes back only
  once the craft is nearly calm. What such a box takes of the budget does not depend on the pace of the moment, the
  smallest boxes have an allowance of their own for theirs (half the budget), and a craft that has one of the larger
  boxes keeps it until another is 1.6 times its size: otherwise a dozen pieces that show their sides and ends by turns
  would pass the boxes round.
- *The gas next to the hull goes half of the way with it* (`GasTurn.comp`), once a corner of the craft has moved a
  quarter of a cell through its box. Away from the hull that share falls to nothing and the gas stays with the
  airflow. Going all the way, gas from the side that meets the air would be carried to the lee and back. Compared with
  a run at 24 times the usual pace, half was nearer than nothing and than all of it.
- *The airflow is the one of the frame.* It is smoothed in inertial axes (5.2), and the box's axes follow it by the
  smallest turn (`FlowFrame.Follow`), so that the box does not roll in the air by itself.

Pace without the turned gas leaves pale lobes beside a craft that passes through nose-on; the turned gas without the
pace is worse than neither.

**The solver** (`GasStep.comp`). One explicit finite-volume step of the compressible Euler equations: HLLE fluxes,
minmod-limited, mirror walls, Courant number 0.25, Mach held to 1.5 to 8 (a hypersonic flow keeps its shape above
about 6) and a ratio of specific heats of 1.2, because hot air spends its energy on breaking up its molecules and so
piles up denser and closer to the hull. Each cell is held to the stagnation temperature and 1.1 times the flight speed,
which keeps the fixed step valid with nothing read back. Cells in undisturbed air cost a comparison.

**When it runs** (`SolveClock`). A new box or shape asks for 16 N steps; a turn for a share of that by its size, and turns
add up, as the runtime eases the airflow over several frames; turns under 0.2 degrees and Mach changes under 3% are
ignored, the box just turns with the flow. Steps go by real time, 6 a frame at 60 frames a second for N of 96 and fewer
for smaller boxes, so that gas crosses every box in the same time. Then it sleeps.

### 5.2 Flight-state sampling

Per `research/atmosphere-data.md`, "Recommended data path":

- Body `vehicle.Parent`; atmosphere `body.GetPhysicalAtmosphere()` (re-fetched every frame); skip when null, when
  `Height <= 0`, or when the barometric altitude is above `Height` (values outside are stale).
- Density, pressure, temperature and speed of sound from `vehicle.PhysicsEnvironment` when it belongs to this
  body and the density is positive, otherwise from `atm.ComputeConditionsAtAltitude(alt)` and
  `Mixture.ComputeSpeedOfSound(T)`.
- Air-relative velocity `vehicle.GetSurfaceVelocityCci()`, rotated to assembly axes
  (`.Transform(body.GetCci2Cce()).Transform(vehicle.Body2Cce.Inverse())`). The flow direction is its negation,
  normalised, low-pass filtered (0.1 s) in inertial axes: in the axes of a craft that tumbles at 2.8 rad/s it would
  trail behind by 16 degrees. The preview's airflow is fixed to the craft and is filtered in its axes. The sample
  keeps the velocity in the body's inertial axes and its length; the rotation is done only for a vehicle that has
  passed the speed test (`FlightSampler.AirVelocityAsmb`).
- A vehicle that is not the controlled one and has no effect is asked only whether it touches ground or water
  (one field) or is outside an atmosphere (`FlightSampler.NotFlyingInAir`: the tests of the sample on the same
  values, the cheapest first) before anything else is read.
- Mixture components from `atm.Mixture.Components` (`component.Gas.Substance.Id`, `MoleFraction`); the
  per-mixture constants are cached by `Mixture.Id` and cleared when a game is loaded.
- Vehicles in ground contact are skipped.
- Time bases: the wall temperature advances with the simulation step (`Universe.GetLastSimStep().DeltaTime`,
  counted once per new step, so it is zero while paused and scales with time warp); the streak phase advances
  with player time times the speed the simulation reaches, `Universe.GetSimulationSpeed()` times
  `Universe.GetAchivedSpeedFraction()` (the share of the set speed that the game's simulation keeps up with, 1
  unless its steps take longer than a frame), from 0 to 10 (`AnimationClock`, `src/Core/Physics`). Taken once a
  frame from the speed and not from the simulation step, it moves on evenly in every frame, where a new step is
  not applied in every frame. The smoothing of the flow direction and the sweeping of effects that are no longer
  needed stay in player time. A test can step the phase while paused: the agent command
  `skyfawkes.animate {seconds}` (`src/Runtime/AgentCommands.cs`) queues seconds that the next frame applies to
  every vehicle's phase as they are, so pictures a known time apart can be taken with nothing else changing;
  `{phase}` sets every vehicle's phase for the next frame, which with the flow speed at 0 holds one moment.
  `skyfawkes.state` reports the clock as `animation`: its speed in the last frame, the rate measured over the last
  second of real time, the cap, and the game's set speed and share reached.

### 5.3 Settings (`src/Core/Settings`, JSON at `<mod folder>/settings.json`)

Plain object with defaults; `Validate()` clamps; atomic, debounced save. `skyfawkes.settings` takes and echoes each by
its camel-case name.

| Tab | Setting | Default | Range |
| --- | --- | --- | --- |
| EFFECT | Plasma, Cast Light | on | |
| | Quality | Medium | Low, Medium, High (5.1) |
| | Intensity, Trail Length, Hull Glow, Sparks (`debris`) | 1 | 0 to 10 |
| LOOK | Glow: Front (`shockBrightness`), Trail (`trailBrightness`), Light (`lightStrength`) | 1 | 0 to 10 |
| | Glow: Saturation | 1 | 0 to 3 |
| | Opacity: Front (`frontOpacity`), Trail (`trailOpacity`) | 1 | 0 to 5; denser gas hides more than its glow replaces and turns into dark ribbons by day |
| | Distance: Boost (`farGlow`) | 1 | 0 to 2 (2.2) |
| | Distance: Start (`farStart`) | 15 | 5 to 200 sizes of the vehicle, 8 body radii each (2.2) |
| | Motion: Speed (`flowSpeed`) | 1 | 0 to 4 |
| | Motion: Streaks (`streakiness`) | 1 | 0 to 2 |
| | Streamers: Brightness, Length | 1 | 0 to 10 |
| | Streamers: Amount (`streamerCount`), Width (`streamerWidth`) | 1 | 0.25 to 4; amount times the quality's number, at most 512 |
| | Streamers: Taper (`streamerTaper`) | 1 | 0 to 4; 0 keeps the width |
| | Streamers: Variation (`streamerVariation`) | 1 | 0 to 3; 0 is even all round |
| | Streamers: Plume Glow (`plumeGlow`) | 1 | 0 to 4; 0 leaves the strands alone |
| | Sparks: Brightness, Length, Size | 1 | 0 to 10 |
| GAS | Detail (`detail`) | 1 | 0.25 to 4; scales the cells a craft's size asks for |
| | Speed (`solverSpeed`) | 1 | 0.25 to 2 |
| | Never Rest (`alwaysSolve`), Fine Glow (`fineGlow`), Slice (`sliceView`) | off | Keep solving a settled gas; draw the soft glow up close at half resolution, not a quarter (6); show a cut through the cells. Never saved |
| PREVIEW | Preview, speed, density, flow | off | Forces an entry on the controlled vehicle. Never saved as on |
| STATUS | Gas from (`gasBody`) | each vehicle's own body | Takes the gas of another body with an atmosphere. Never saved |
| | Debug timings | off | |

"Reset Look" (`resetAdvancedLook`) puts the LOOK tab back, "Reset All Settings" everything.

### 5.4 UI

- A submenu in the Mods menu of the game's menu bar: Mods > Sky Fawkes, holding "Enabled", ticked while the
  effect is on and greyed out until the runtime is ready, and "Settings", ticked while the settings window is
  open. A click on either changes it and closes the menu.
  - Mods is the menu StarMap draws for the entries mods register with its menu service
    (`IModMenuService.AddModMenuItem`). That service adds a plain item and nothing else: no submenu, no tick, no
    greyed-out state. So the mod does not register with it. It draws its submenu through the repository's shared
    `ModsMenu` module (`shared/ModsMenu/`, also used by the other mods with several entries), from a postfix on
    `Program.DrawProgramMenusHook()`, inside `BeginMenu("Mods")`: Dear ImGui appends to a menu already begun in
    the same frame under the same label, so the submenu lands in StarMap's menu below the other mods' entries
    when there are any, and makes the Mods menu when StarMap has drawn none.
  - While the Mods menu is open the module tells the viewport that the menu bar is in use
    (`IGameViewportLifecycle.SetMenuBarInUse`), as each of the game's own menus does. Without it, with the
    game's "Auto-Hide Menu Bar" setting on, the bar and the menu with it go away as soon as the pointer moves
    down onto the entries.
  - `skyfawkes.state` reports `menu.installed`, `menu.barShown` and `menu.open` (the last two for the frame just
    drawn) and `settingsWindow`; `skyfawkes.settings window=` shows or hides the window.
- A settings window in `[StarMapAfterGui]` in the game's console style (`ConsoleStyle` shell, signature `MSC-SFX`, rows
  and wells from `shared/ConsoleUi`) with the five tabs of 5.3. It says little: a name and a value a row, the rest in
  tooltips. The window takes the open tab's height, and the footer shows a fault, a renderer failure, a save error or
  "Preview on". Values are drag wells: dragged, 0.01 a pixel, or double-clicked to type.
  - GAS also shows the controlled craft's box and "Restart Gas"; STATUS the flight, the entry state and the renderer, and
    "Copy Diagnostics".
  - `skyfawkes.settings tab=` opens a tab; `skyfawkes.state settingsUi` gives the open tab and the centre of each control
    drawn in the last frame (what `ui.pointer` takes), with points 50 and 100 pixels right of each value for a drag, and
    `gas<Body>` points while the Gas From list is open. The window scenarios click at these.

### 5.5 Loader contract

`[StarMapMod] SkyFawkes.Mod` with `[StarMapBeforeMain]`, `[StarMapAfterGui]` and `[StarMapUnload]` only, and a
public constructor without parameters: the mod takes none of StarMap's services. It is built against StarMap.API
0.5.4; an older loader has not been tried. The "all mods loaded" moment is taken from the mod's own postfix on
`ModLibrary.LoadAll(IContentLoadProgress)`, installed in BeforeMain, because StarMap releases up to 0.5.2 cannot
forward `ImmediateLoad`/`AllModsLoaded` on this game build. The Unload hook runs after the device is gone and must
not touch the GPU.

Other hooks: `Program.OnGameLoaded()` postfix (reset per-world caches), `SaveSystemRestart.RestartInto(string,
string)` prefix (flush settings), and `Program.DrawProgramMenusHook()` postfix (the menu, 5.4). The menu hook has
a Harmony id of its own, so it stays when the others are removed after a failed initialization and the settings
window that shows the fault can be opened again.

## 6. Renderer (`src/Rendering`)

**A view** (`PlasmaRenderer.Draw.cs`). Views are the visible main and secondary ones that render vehicles; the
reflection probes are skipped, and so is the editor. For each:

1. Craft in sight are sorted back to front and their parameters written to this frame's part of a host-visible buffer.
   The part of the screen each can cover bounds its draw and the pass.
2. **March** into a half-resolution RGBA16F target: colour, and in alpha how much of the scene the gas hides. The far
   faces of the box are drawn, so it works with the camera inside. A ray ends at the scene's depth, which is sampled and
   never attached, so the depth format and MSAA do not matter to it. Empty blocks of 4x4x4 cells are stepped over while
   a step is under 1.5 cells; with longer steps the look-up cost more than it saved. Behind the box a ray samples the
   box's last cells, wandering with the noise, to the end of the trail; there it is stepped by what it moves across
   the trail, up to half a body radius at a time, so a view along the trail does not take the most steps for it. The plume round the
   streamers goes into this target too, in 12 pieces a streamer: it is wide and soft, and from inside the wake it
   covers the screen many times over. After it, for a craft the camera is within 8 body radii of (of its
   box drawn out to the end of its streamers), the strands that are spread out beside the camera (2.1); the shader
   spreads none of another craft.

   Both soft layers of such a craft, the plume and those strands, are drawn at a **quarter** of the view's resolution
   instead, into a target of their own that is laid over the half-resolution one by the join below (`DrawQuarters`,
   `LAYER_QUARTER`, `LAYER_UP`). From behind and inside the trail they were half to two thirds of what the plasma cost
   (9.1). It is not the same to the pixel: a hull's outline differs by a line a pixel wide, and a part thinner than
   four pixels can take the glow behind it. Farther away the layers stay at half resolution, because there the
   streamers are only a few of the larger pixels wide and nothing is saved. **Fine Glow** (GAS tab, `fineGlow`) draws
   them at half resolution everywhere, to compare.
3. **Join** at full resolution: a pixel takes the mean of the nine half-resolution pixels round it that saw a surface
   about as far away as its own, so the grain of the march is gone and the craft's outline stays sharp. Premultiplied
   blending into the view's colour attachment (the multisampled one when there is one).
4. **Streamers and sparks** in the same pass, instanced without vertex buffers. Their number is the same at every
   distance down to a body radius of 6 pixels; below that the streamers thin out to 36 and the sparks to none at 3.
   They test the sampled depth themselves. The strands have 24 pieces each.

The bindings of a view name its depth image. The game rebuilds that image in place when the view's size changes, and the
new one can get the old one's handles, so they are kept by `RenderImage.Generation`. Told apart by handle they pointed
at freed memory now and then, and the graphics device was lost.

Barriers go through the game's `BarrierBatch`; the depth is put back for the game's next pass.

**Interpolation overshoot.** With MSAA a fragment's centre can lie outside its triangle, where a varying is extrapolated.
So every varying of a pass drawn into the view is `centroid` and clamped where it is read, or `flat`.

**Lights** (`PlasmaRenderer.Lights.cs`). Two unshadowed point lights a craft, one ahead of it and one in its trail, added after the game clears its list. They flicker with the gas (`LightFlicker`). From a craft's own cabin there
is one light just outside each window its glass mesh holds (`WindowShapes`) instead, twice as lively, and these go to
the game's ray tracer as well when it lights the cabin.

**Resources.** Pipelines are built once, those that draw into a view once per colour format and sample count.
`RetiredResourceQueue` frees what a frame in flight may still use. When the game recompiles a shader the pipelines are
made anew and all gas starts over.

## 7. Source map

| Folder | Holds |
| --- | --- |
| `src/Core/Physics` | Entry model, species, gas tables' fallback, look mapping and tuning, `FarLook`, light flicker, animation clock |
| `src/Core/Gpu` | `CraftShape`, `DetailPlanner`, `GasPlacement`, `SolveClock`, `PlasmaFrame` |
| `src/Core/Geometry` | `FlowFrame` (axes across the flow), `WindowShapes` (windows in a glass mesh) |
| `src/Core/Settings` | Settings, their file and autosave |
| `src/Rendering` | `PlasmaRenderer` (frame, compute, draw, lights, resources), `CraftGas` (one craft), `GasBox` (its GPU memory), `GasVoxels` (voxelizer), `GasPush` (blocks shared with GLSL), `GameProfiler` |
| `src/Runtime` | Hooks, flight sampling, the game's gas tables, per-vehicle state, settings window, agent commands |
| `tests/core` | Checks without the game |
| `tests/game` | Scenarios and test vehicles |
| `tools` | Checks of shaders, hooks and package |

## 8. Verification without the game

Commands from the repository root (`M=mods/sky-fawkes`):

| Check | Command |
| --- | --- |
| Core logic | `dotnet run --project $M/tests/core/SkyFawkes.CoreChecks.csproj -c Release` |
| Build against the game DLLs | `dotnet build $M/SkyFawkes.slnx -c Release` (0 warnings) |
| Shaders: blocks, bindings, constants, and compiled with the installed game's compiler | `python3 $M/tools/check_shaders.py` |
| Stage and archive | `python3 $M/tools/validate.py --stage`, `python3 tools/release/check-release-archive.py artifacts/stage/sky-fawkes artifacts/dist/sky-fawkes-<version>.zip` |
| Hook signatures, and every game member the mod uses | `dotnet run --file $M/tools/inspect_host.cs -- <KSA.dll> artifacts/stage/sky-fawkes/SkyFawkes.dll --project $M/SkyFawkes.csproj` |

`$M/tools/check_all.sh` runs all of these.

### 8.1 Releases

`.github/workflows/sky-fawkes.yml` builds the mod through the repository's reusable release workflow; the tag
scheme (`sky-fawkes-MAJOR.RUN.0`, betas `-beta`), channels, retention and changelogs are described once for every
mod in the repository's [releases](../../../docs/releases.md) and [CI workflows](../../../docs/ci-workflows.md)
concepts. What is particular to sky-fawkes:

- `MAJOR` is `2` (`release-major.txt`); the stand-alone repository's releases were `1.N.0`.
- The workflow starts when anything under `mods/sky-fawkes/` changes except its docs, Markdown, changelog, in-game
  tests and harness layer, or when the harness SDK (`harness/sdk/`, compiled into the mod) or the shared build
  layer changes.
- After the Release build its checks are `tools/validate.py --source --stage`, the core checks and
  `tools/inspect_host.cs`. CI does not compile the shaders (`tools/check_shaders.py`): that has not been run on
  Linux. `tools/check_all.sh` on a developer's machine is what covers them.

## 9. In the game

### 9.1 Run in the game

On KSA 2026.12.16.6121 and StarMap 0.5.4, 2026-12-27, `low` at 960×540, with Webcast Telemetry Overlay 1.3.0
and its Flight Recorder enabled, `capsule` passed in both load orders. The five-part capsule at 60 km and
7 km/s had a 96-cell box again. With the overlay first, `hook-cost` and `game-profiler` passed. With sky-fawkes
first, `second-view` passed and the recorder saved a silent 161-frame clip showing both plasma and telemetry.
With the overlay removed, `smoke`, `capsule` and `iva` passed on the same build.

On KSA 2026.12.16.6121, 2026-12-24, same machine: all 27 scenarios passed; the craft's sizes and the pictures with the flow
held are those of 6067 (the numbers are in `docs/upgrade-ksa/mods/sky-fawkes.md`, "Upgrade history"). The costs below were
measured on 6067 and not again.

On KSA 2026.12.7.6067 under Windows 11 with an RTX 5090, 2026-12-12, through the harness at 1920x1080. All scenarios of
`tests/game/scenarios` passed in the `low` profile; `smoke`, `capsule`, `iva`, `break-up`, `large-craft`,
`launched-design` and `second-view` also in `high` (the game's default graphics, 2x MSAA). The pictures were looked at.

Seen working: the capsule, Gemini 7, `flexo-1i` (2336 meshes) and the station `purrpose-two-1a` (25884) at several
attitudes; a whole entry flown from 110 km; three pieces of a craft glowing at once, each with its own gas; a craft from
3 to 3000 radii; the plasma at ten bodies and Io's gas over Earth; kittens riding outside on
Wing Walker's seats, with their own shock and wake; the cabin; a second view; the Profiler and settings windows; a window resize.

What it costs, GPU ms, plasma settled, `flexo-1i` at 50 degrees:

| View | Glow + streamers | Mesh renderer before, far, near and close (measured for the spike, similar views) |
| --- | --- | --- |
| 12 radii away | 0.05 | 0.12 |
| 2.2 radii | 0.16 | 0.35 |
| 0.9 radii | 0.22 | 0.69 |

- At 2.2 radii quality Low takes 0.10 and High 0.24. The whole frame (about 3 ms) grew by 0.04 to 0.23 ms with the
  plasma on, medians of two or three alternations; it drifts by about 0.2 by itself.
- Streamers alone, `low` profile, 2.2 radii, other games running: 0.05 for the launcher and the capsule alike, against
  0.12 for as many as there were before and as even in width (settings switched back and forth in one run, medians of
  four). The profiler's average is over 300 frames: wait it out after every switch. With the plume round them 0.05 to
  0.07 at 2.2 radii, against 0.02 without, and 0.05 to 0.06 either way at 14 (medians of three). Solving with their
  paths took 0.54 and 0.59 ms in an earlier, quieter run.
- The streamers of long craft drawn in and the flame that splits later (2.1), glow and streamers together against the
  build before, 1920x1080, profile with vsync off, world paused, medians of three, 2026-12-14: the robot from the side,
  above and behind 0.230 to 0.226, 0.257 to 0.256 and 0.639 to 0.654, the booster cluster 0.295 to 0.286, 0.420 to 0.412
  and 0.573 to 0.533, the capsule 0.193 to 0.185, 0.250 to 0.243 and 0.830 to 0.863. The gas pass was not in it: it
  stands still in a paused world.
- Round streamers against the flat ones before them, glow and streamers together, 1920x1080, GPU ms: the booster
  cluster from ahead 0.28 (0.43 before), from inside its wake 0.93 (0.93), from the wake's side 0.61 (0.84); the capsule
  from inside its wake 0.73 (0.55); from the side 0.23 (0.31), far away 0.09 (0.09). With the plume at full resolution
  the cluster's wake took 4.9.
- The same box at every distance (2.2), the capsule over Titan, glow and streamers together, frame caps off, the
  version before measured between two runs of this one in one sitting (2026-12-13, a slower hour than the rows above:
  the whole frame took 2.2 to 3.1 ms of the card). From the side at 3.4, 12 and 40 radii: 0.36, 0.27 and 0.23 (before:
  0.48, 0.20, 0.28); from inside the wake: 1.02, 0.56, 0.35 (0.82, 0.36, 0.56); at 110 radii 0.25 (0.47). So the cost
  falls with the distance, and 12 radii costs 0.07 to 0.2 more than with the small box it had there. Stepping by the
  cell at every distance it was 0.36, 0.32, 0.58 and 0.86 at 110 radii: dearer the farther. The glare alone took 0.15
  of that with 64 reads in its vertices, 0.03 with 16.
- With the copies of the field, forming strands in the half-resolution layer, the trail stepped by what a ray moves
  across it and the brick test on short steps only (2.1, 2.2, 6), in one sitting with the two versions before
  (2026-12-13, the same capsule, glow and streamers together): from the side at 3.4, 12, 40 and 110 radii 0.42, 0.24,
  0.19, 0.22 (the same box at every distance alone: 0.36, 0.26, 0.22, 0.22; the small box far away before that: 0.48,
  0.19, 0.29, 0.46); from inside the wake at 3.4, 12 and 40 radii 0.92, 0.49, 0.30 (0.98, 0.55, 0.34; 0.88, 0.36,
  0.60). Near from the side the wide roots of the strands cost 0.06. From inside the wake at 3.4 radii the strands
  spread out beside the camera cost 0.03 to 0.05 in their half-resolution layer (2.1); readings of that view differ
  by 0.1 from one start of the game to the next, so versions are only compared within a sitting. A strand's own
  layers do not read the plume's noise, which at 40 radii saves 0.01. At 12 radii the capsule is still drawn from the
  full field (2.2); from the half-size copy it took 0.16 and 0.44.
- Solving a box of 96 takes 0.60 to 0.66 ms a frame while it lasts, four or five seconds after a craft starts to glow,
  changes shape or grows out of a streak; no longer when the camera moves away or comes near. Three pieces at once, just apart: 0.18 glow, 0.35 to 0.42 gas. The station: 0.12 to 0.18 settled.
- With vsync off (2026-12-13; `docs/game-tests.md` on reading GPU time), the flow held, 400 to 630 frames a second
  and the card fully busy. The rows above were read with vsync on, at 60 frames a second, where the card's clocks rise
  and fall by themselves and one held picture reads 0.05 to 0.40 ms: they compare two versions of one sitting, and
  are not what a view costs. Glow and streamers together, GPU ms, medians of four readings that agree to 1 to 3%, the
  `low` profile's graphics (the game's default graphics with 2x MSAA: the same to within 0.08):

  | View | Capsule (Titan) | `flexo-1i` at 45 degrees | `purrpose-two-1a` at 45 degrees |
  | --- | --- | --- | --- |
  | Side at 3.4, 12, 40 radii (the large craft: 1.5, 5, 18) | 0.32, 0.12, 0.08 | 0.75, 0.22, 0.09 | 0.76, 0.19, 0.10 |
  | Behind at the same distances | 0.90, 0.21, 0.11 | 1.33, 0.43, 0.14 | 0.95, 0.43, 0.14 |
  | Head-on, near | 0.22 | 0.45 | 0.49 |
  | Inside the trail, deep and far | 1.16, 0.52 | 1.39, 0.68 | 1.01, 0.58 |
  | Solving, a frame | 0.35 to 0.45 | 0.42 | 0.36 to 0.47 |

  The capsule at 110 radii 0.055; at 3840x2108 from the side 1.04 and 0.20, from behind 2.68, inside the trail 3.38;
  with a second view following it 0.39 against 0.32; three pieces of a craft that came apart 0.84, 0.52 and 0.15 at
  4, 12 and 40 radii; nothing glowing 0. Where it goes, the large craft near from the side: the strands at full
  resolution a third, the plume's layer a fifth, the march a fifth, the layer of strands by the camera 0.04 to 0.06;
  from behind and inside the trail the plume's layer and the layer by the camera are half to two thirds. Of a
  streamer's pixels the shading is the cost, on pixels that show: their vertices read nothing, the quads' pixels
  before shading 0.1, and all their texture reads together under a fifth. Of the solver the six steps are 0.12 to
  0.17, the field 0.10, the walls 0.05. The join is 0.01 to 0.02 and the trail's part of the march under 0.01.
- All of that is with the plume's layer and the layer by the camera at half the view's resolution, as Fine Glow still
  draws them. At a quarter for a craft the camera is close to (6), the two ways measured in turn in one sitting
  (2026-12-13), half to quarter, GPU ms:

  | View | Capsule | `flexo-1i` | `purrpose-two-1a` |
  | --- | --- | --- | --- |
  | 1920x1080: side, close | 0.32 to 0.27 | 0.77 to 0.61 | 0.76 to 0.61 |
  | Behind, close | 1.03 to 0.59 | 1.37 to 0.83 | 0.98 to 0.56 |
  | Inside the trail, deep | 1.20 to 0.82 | 1.44 to 0.70 | 1.03 to 0.54 |
  | 3780x1980, 2x MSAA: side, close | 0.94 to 0.73 | 2.33 to 1.77 | 2.38 to 1.80 |
  | Behind, close | 2.63 to 1.60 | 4.59 to 2.54 | 3.28 to 1.69 |
  | Inside the trail, deep | 3.49 to 2.15 | 4.88 to 2.18 | 3.47 to 1.65 |

  Views from farther away cost the same. The pictures differ by 0.02 to 0.12 of 255 on average: the hull's outline by a
  line a pixel wide (up to 20 of 255), and parts thinner than four pixels take the glow behind them (the station's
  railings, up to 125 of 255 at 1920x1080, 100 at 3780x1980). In motion at 3780x1980 (the camera turned by a twentieth
  of a degree a picture, and the gas moved by a tenth of a second) at most 70 of 7.5 million pixels change by more than
  12 of 255 other than they do at half, and a craft that crosses from one way to the other as the camera moves away
  shows no step: 0.04 of 255. Drawing the thin parts at half resolution mends them, but then the dear views cost only
  an estimated 8 to 33% less, not 13 to 51%; with every craft at a quarter the streamers' edges differ from 5 radii on and far views cost
  0.015 more. The second target adds a quarter of the half-resolution one's memory: 1 MB at 1920x1080, 4 at 3840x2160.
  All scenarios but `wing-walker-seats` passed with it in the `low` profile.
- A craft that tumbles, solving only, vsync off, 2026-12-14, new build and then old: a rocket in twelve pieces 3.3 to
  4.5 ms with both large boxes taken, against 4.0 to 5.6 before; one booster at 2.5 rad/s 1.0 ms against 0.7, but the
  same booster put down without a spin read 1.0 against 0.7 as well. Another game shared the graphics card, so none of
  this settles the cost: measure it again on an idle machine.
- Hooks on the main thread: 0.0026 ms with nothing glowing, 0.023 ms with one craft glowing, 0 bytes allocated in 600
  frames of either (`hook-cost`).
- First glow after the game's start: the slowest frame took 21.7 ms, against 18 to 19 for the slowest of any 3 seconds at
  60 frames a second.
- Memory: 76.3 MB a craft with 96 cells, 2.8 MB with 32. A craft in the budget has the 96 at every distance down to a
  streak; before it had 2.8 MB from about 10 radii on. Nothing is released while a far craft is drawn from a copy:
  the solver's state (54 MB) and the walls are needed as long as the gas is solved in the full box, and the field
  alone is 13.5 MB.

### 9.2 Not run

- AMD and Intel graphics, Linux, and any graphics card slower than the one above.
- 4x and 8x MSAA, ray-traced cabins (`high-rt`), Vulkan validation layers, `spirv-val`.
- More than three craft glowing at once; the limits of 16 fine boxes and 64 craft are only checked in the core checks.
- Whole entries flown on bodies other than Earth (the capsule was held in one at each), and sessions of hours.
