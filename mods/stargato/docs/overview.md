---
type: Guide
title: Gate projection and traversal
description: How the two views and the one physical kitten share the same transform.
---

# Build

From the repository root with the pinned snapshot available, run

```sh
dotnet build mods/stargato/Stargato.slnx -c Release
dotnet run -c Release --no-build --project mods/stargato/tests/core
python mods/stargato/tools/projector.py --check
python tools/release/validate-stage.py artifacts/stage/stargato --mod-id stargato --project mods/stargato/Stargato.csproj
```

The entry assembly includes the bridge attribute. It loads independently of the harness and Purr2D2.

## Projector aim

The reticle controls placement. Only the arm and emitter follow a smoothed target. The hand tracks yaw and pitch in suit space once per frame, using a 75 ms exponential lerp capped at 240 degrees per second and 12 degrees per update. It steers up to 55 degrees right, 22 left, 40 down and 14 up. Behind the suit it eases back toward center. Projecting that direction to 10 m keeps near hits from reversing the wrist. While the pointer stays in the viewport, the arm can hold its last valid pick for 80 ms across a missing depth sample. This never supplies a hit to a click.

## Projector audio

Run `python mods/stargato/tools/projector_audio.py` to regenerate the four original mono 48 kHz PCM files. The generator uses the oscillator sweeps and filtered noise from the first showcase. The descending stow cue is a shorter variation of the equip sweep. KSA loads the samples from `Assets/Sounds.xml` and retires the one-shots on its SFX bus.

Power cues follow explicit equipment changes. A rejected shot, refined depth sample, restored save or gizmo edit does not fire a second sound. Solid and dashed openings play at 1× and 0.8×. At a completed crossing, place one stationary emitter at whichever gate is closer to the audio camera. Use the incoming speed relative to the moving entrance, including its rotation. Pitch rises from 0.88× at rest to 1× at 3 m/s and 2× at 28 m/s. The XML ignores simulation speed to avoid applying time warp pitch on top of that curve.

## Raygun assets

The [first concept](../art/Stargato-01.blend) and [approved portal-badge model](../art/Stargato-02.blend) include their packed wear texture. Only the second feeds the game. Run the following from the repository root after editing the model in Blender 5.3.

```sh
blender --background --factory-startup --python-exit-code 1 --python mods/stargato/tools/bake_projector.py
python mods/stargato/tools/projector.py
python mods/stargato/tools/projector.py --check
```

The bake operates on a temporary copy in memory. It evaluates the modifiers, joins the pieces, removes collapsed bevel corners, unwraps the mesh and bakes 512 px diffuse, normal and packed occlusion/roughness/metallic maps. The Blender emitter origin becomes the in-game muzzle with +Y forward and +Z up mapped to avatar +Z forward and +Y up. Keep the grip 235 mm behind and 94 mm below that origin.

GLB mesh 0 is the fixed housing. Mesh 1 contains the plasma and crystal materials (authoring slots prefixed 08 and 09). Its first half of the charge texture controls the shaft and collars. The second half keeps the lenses lit. Only this mesh changes its material handle on a new shot. For palette-only edits change `CHANNELS` in `tools/projector.py` and run the two Python commands. CI checks the source and baked assets against `art/bake.sha256` and regenerates the charge maps in memory. No Blender files ship in the ZIP.

# Projection

`Sight` samples the cursor in the flight viewport. After the opaque and translucent prepasses, `Pick.comp` reads the nearer reverse-Z value at the cursor and four neighbouring pixels. It unprojects the points with the inverse camera matrix. Each resource frame has a separate mapped buffer. `SurfacePick` consumes it on reuse with that frame's camera pose, click and kitten up axis (body −Z). The shorter one-sided differences across the depth image estimate the surface normal. Clearing and stowing cancel outstanding requests. The height-map fallback uses the planet's outer terrain bound. Neither path limits shot distance.

V and the surface button switch the initial orientation. In perpendicular mode the illuminated front faces the shooter projected onto the hit plane. The surface normal becomes the up axis and the bottom edge sits at the hit, including at custom sizes. A head-on shot uses the picked frame as a tangent fallback. Mode and size travel with the depth request so both the immediate and refined hit agree.

On button-down the current ray uses an exact hover match, or a CPU trace against terrain and vehicle geometry. The latter estimates the ground normal from four height samples. Rendered depth refines the same mount by shot ID, including scenery without colliders. A quick release preserves the final drag angle. A later shot, channel switch or clear cannot inherit a delayed correction. The hit normal faces the ray origin. On near-horizontal surfaces the wide edge is nearest the shooter. Elsewhere the vertical is the projected suit up vector. The picture sits 5 cm off the face. A separate transfer plane stands off another 50 cm on walls or 70 cm on floors to clear the suit. Its offset follows the alignment with the initial support, including after a second drag lowers the gate again.

## Controls

While equipped, reserve plain G from EVA supplies and left presses from the game controller. ImGui still sees the events. The radial menu prefers the nearest gate under the pointer on the selected channel, then the last edit target, then the last available local shot. A remote end can be selected, but a 3D handle requires the selected center to be in the main camera view on the current body. G works over the channel tabs and reports an empty selection. Switch changes the edit target while keeping the ring open and the next shot unchanged. It requires a resolvable partner. Drawing and hit testing use an angular inset of `asin(3.5 / radius)` in unscaled UI units. Each straight edge stays 3.5 units from the shared divider along its entire length, including on hover. The four wedges are Translate, Rotate, Switch and Scale. Selecting a transform hides the ring. G closes editing. Releasing a handle commits the change and returns to the same ring. Escape restores the mount from the start of the drag. Clicking empty space before a drag returns to the ring. Placement still uses a vertical drag with a bottom hinge and a signed angle gauge.

`GateGizmo` registers one KSA `GenericGizmo` for the active tool. It uses the vehicle editor’s meshes, per-viewport segments, hover highlight, edge-on ring preference and `RaycastEgo`. KSA clears segment activity after each render. Only the main viewport gets handles. Translate and Rotate use 1.5 times the Scale gizmo’s screen size. The arrow mesh is wider across its shaft. Each rotation axis uses two overlapping native circles, inset and outset by 1.5%, with extra thickness along the axis. Both segments map to the same axis for hover, picking and highlighting. Each frame projects right, up and normal from the resolved gate. The captured axis and initial pose drive edits in the owning mount frame. Rotation uses a ray-plane angle around the center, with a projected tangent for edge-on rings and a six-degree snap zone every quarter turn. Translation along the normal consumes any remaining clearance as the image lifts off its support. Scale stays uniform. Returning to the ring or resetting input unregisters the gizmo.

The gizmo guide keeps the tool and controls on the first line. Its second line displays all three values and outlines the hovered or grabbed axis. The placement drag sets the reference pose after hinging and surface refinement. Both poses are local to the same host, so a moving deck does not change the readout. Translate projects the center displacement onto the visible axes. Rotate uses intrinsic XYZ angles relative to the placed basis and folds Z into X when the Y rotation aligns the two axes. Scale shows the uniform percentage on each axis. Only the displayed values round to tenths.

Stowing, switching channels and changing worlds clear input state. StarMap registers the Stargato console window once. The Enabled switch reads the current hand binding and calls the same `Mod.ToggleEquip()` as P. It is independent of saved preferences and Restore defaults. The console body contains the equip switch, two sliders, Alternate views at rest and an EVA shortcut guide. The footer holds Restore defaults and reports when EVA is required. The optional alternate-view setting, slider values, HUD placement and size, and the V placement mode persist in the instance’s `stargato/settings.json` after interaction.

`Projector` binds an animation processor to the current character. `ProjectorPose` solves the arm from measured rig lengths and puts the grip at the finger roots, with a wrist turn and finger curl. The mesh is authored in metres with its origin at the emitter. The rig uses centimetres. Stowing removes the processor and restores the previous MMU attachment flag.

On click, `Mount.Trace` compares the nearest vehicle mesh or collider against the same frame’s depth sample. It records the assembly transform at submission time. A matching gate lives in assembly coordinates, so a delayed GPU result cannot leave it behind. Both the camera and solver resolve this frame against the current vehicle. Other surfaces use the planet frame.

# Traversal and views

Each endpoint has its own celestial frame in CCF metres. The crossing test carries the previous sample with the mount. Exit velocity adds the new surface velocity after mapping motion relative to the entering surface, including rotation. A parent change uses KSA’s Teleport with a new inertial orbit. A half turn about local up maps the incoming direction into the exit frame, preserving handedness. `Crossing` finds the earliest front-to-back intersection of the centre-of-mass segment with a finite opening. The remaining step maps through the exit, with a minimum 4 cm outward clearance. It never sweeps the discontinuity between the gates.

`Traversal` commits motion after vehicle results have been applied and before the next worker dispatch. It synchronizes the orbit, kinematics, locomotion targets and followed orbit camera. Gravity and contacts continue to act on subsequent steps. No second physics body, force loop or invulnerability period is created.

`GateViews` prioritizes the nearest visible entrance of each channel before any second entrance, leases available secondary viewports and maps the eye and camera axes through each pair. `GatePass` samples their resolved images in the main opaque pass with reverse-Z depth. The chase camera sees only the mist from the back. With the clipping shaders ready, a camera behind the plane keeps its lease but skips rendering the invisible feed. The native feed tests the full trapezoid against each normalized frustum plane. The outermost of the two edges determines visibility with 1 cm of margin. The padded sphere remains the mist bound. Hidden views retain their leases but rank behind visible openings.

**Alternate views at rest** defaults to off. When enabled, stable lenses stagger their refresh by index after nine consecutive quiet camera updates. Thresholds are 1 mm of eye motion and 0.00015 of forward or up vector change. The image must have been rendered in the previous frame on the same leased render target. Pose or projection changes, visibility loss, crossings, reveal animation and surface rebuilds break reuse. KSA still calls OnFrame for a hidden viewport. Only the remote world skips rendering. Mist, aperture compositing, picking and traversal continue at full rate.

The fallback crossing copy requires the original pose path when clipping is unavailable. `GateEcho` routes the EVA draw submissions through a thread-local slice. `ClipShaders` adds a signed distance to KSA’s vertex outputs in memory and discards negative fragments in the matching depth, opaque and translucent passes. Each copy keeps its own front half. Mapping reverses local depth. A remote planet receives a physical handoff without an extra float-space mesh copy.

## Rendering the rim

The four channel buttons share row centers with Next, Surface, Size and the shortcuts. The three labels align to the right with a 0.55 em gap before the controls. Drag the six dots beside channel 0 to move the window. The dots turn amber when a view warning is available on hover. The lower-right grip scales all content and hit boxes uniformly from 0.6 to 1.8 times the game font. Saved fractions use the space left over after subtracting the panel from the viewport work area. `tools/projector.py` generates the two materials per channel and `ChannelColors.g.cs` together. Both ends share the channel color. The first rim is solid, the second dashed. The same patterns identify live ends on each tab, the edit target on Switch and the next shot on the reticle, emitter and beam. Save fields and harness commands identify ends by rim pattern. `Lamp.Linear` converts the sRGB palette to linear values for the HDR target.

The HUD sets a default size per channel for new shots. Apply explicitly copies that size to the live mounts. The radial control edits one mount. Resizing a standing gate holds its sill fixed. The image, mist, pointer selection, suit slice and crossing use the same taper. Half-width varies from 0.71875 m at the top to 0.8625 m at the bottom at default scale, with the image feathered inside the rim. Between unequal gates only the contact offset scales. Relative velocity, the remaining step and the physical body stay full size.

The first frame draws a single glowing line across the centre. A quadratic ease-out clock in real milliseconds moves both edges of the mask over the fixed image, mist and particle positions. Each bar is 120% of the bottom width. Clearing or replacing an end removes it from physics immediately. Its closing visual starts at its current reveal and can borrow a spare camera behind active links. Closing visuals never enter the suit-slicing pass or a save.

The main pass writes depth for both remote images first. It then draws the mist with depth testing and no depth writes. Both pipelines blend premultiplied RGB and preserve destination alpha. The mist pass requires no texture descriptor, so even a first shot has depth-tested effects with the HUD off.

Seven intersecting strips sweep a soft density profile around a trapezoidal tube. The shader measures distance to each finite dash, so the core and halo curve around the tips. Three periods span each horizontal edge and four span each side. Particles fade in the gaps. Each corner stays lit. The fallback uses the same spacing. Noise moving in opposite directions on the two rings breaks up the core. Each gate emits 112 smoke puffs and 208 sparks as camera-facing quads distributed in three dimensions. The vertex shader derives their positions from instance ID and elapsed real time. There are no persistent particle objects. The rings animate with simulation time paused.

## Profiling

Open View > Profiler. CPU rows start with `Stargato.` and GPU rows start with `Stargato `. The [harness test](game-tests.md) reads the same data. The shared helper only opens zones when KSA records. Leave it closed for normal play. The extra data is collected on request by `stargato.profiler`.

| Row | Work included |
|---|---|
| Input, Views, Camera | Input and editing, animation and feed assignment, then camera poses |
| Traversal | Solver handoff, vehicle sampling and crossings |
| Projector, Pose, Echo | Hand binding and material, animation and submission, suit clipping decisions |
| Hud, Editor, Settings | HUD and fallback overlay, radial controls and gizmo readout nested inside Hud, separate console window |
| CPU Depth, Render | Pick readback and compute recording, gate and mist recording |
| GPU Depth, Gates, Mist | Pick dispatch and barrier, aperture composite, mist and scan lines |

GPU timing for rendering the remote worlds appears under KSA’s existing Secondary Viewport row. This includes other mods’ views. KSA also batches the projector and clipped suits into its own mesh passes. Do not add the nested Editor time to Hud.

Depth previews keep a value-type gate until a shot needs a persistent mount. Keep dynamic HUD labels as frame-local ImString values. Console slider text uses a stack span because KSA accepts UTF-16 there. The radial menu caches only unit directions so window position, scale and hit testing remain live. Palette conversion happens once. Saving, equipping, firing, acquiring views, switching tools and requesting diagnostic JSON can allocate.

## Ownership and saves

Each channel has a pair, a shared next shot and one roster ID per placed end. New guns select zero. Changing a gun’s channel cancels queued pointer samples, leaving the gates intact. Equipping binds the hand and retains saved defaults. Every vehicle simulated in an active physics bubble can traverse a pair, including EVA kittens. A vehicle crosses as one body when its center enters the aperture. Only kittens use the extra pose and the locomotion servo correction. Rover wheel state and crew remain with the same vehicle. One segment per traveller is checked against all pairs on that body. The earliest intersection wins. Stowing, boarding, changing vehicle control and hiding the HUD leave those gates intact. O clears only the controlled kitten's ends on the selected channel.

After a successful uncompressed save, `PortalSaves` writes `stargato.json` beside `universe.xml`. Stargato accepts only its version 1 format. Each channel stores its next shot and its solid and dashed ends. Each end records the owner, celestial ID, optional vehicle ID, current pose and original placement pose for the gizmo readouts. The file also records per-kitten channel selections and per-channel sizes. Replacing the world releases camera leases and clears runtime references before the new save is applied. No camera, actor, animation or Vulkan handle is serialized. HUD and placement preferences live separately in `stargato/settings.json` in the game documents folder.
