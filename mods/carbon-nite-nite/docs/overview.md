---
type: Implementation
description: How the native cryotube binds a crew member to a pressure collar, pauses exposure and animates the chamber.
---
# Building

The glass faces −Z. The original PressureCollar at index 0 remains the only ToSurface connector. The Back stack node shares that position and normal (+Z) through AlignedGroups. Top and Bottom sit at ±0.949 m on X. Left and Right sit at ±0.7125 m on Y, clearing the coolant fittings. All four are 0.50 m forward of the rear plane. Opposing pairs mate with their windows facing the same way. Keep the connector order stable because vehicle XML stores indices.

The cryotube alone sets `CrashTolerance="1e12"` (1 TPa) in `assets/CarbonNiteNite.xml`. KSA uses this pressure instead of deriving a limit from mass and collider volume. Empty and occupied tubes share the same limit. Other parts can still break, and KSA can still destroy the entire vessel.

# Crew and persistence

The package ID is `carbon-nite-nite`. The Out of Options pressure collar mounts radially to a cabin. Only its surface joint can override a habitat's surface restriction. Other disconnected habitats and blocked connectors retain their rules. An EVA-only approach uses a stationary EVADoor aligned to CNN_Berth. A kitten already seated by stock crew assignment must go on EVA first. Wake checks the aligned door, native EVA eligibility and power before starting. At 20% remaining, with the door fully open, EVADoor.SpawnEva hands the same passenger to KSA. It removes the assigned crew member, equips and pays for the suit and creates a selectable KittenEva. The cryotube skips the stock camera and control switch for this release only. The final animation pose uses the stock backpack's approximate radius and centre of mass. A single attitude adjustment matches the pod axes without changing the native orbit. The arm retracts to its port before the door closes.

KSA apportions tank air among occupied zones. An all-frozen zone has no share in the cached forecast. During the wake check and actual suit fill, the mod counts the exiting kitten in a fresh flight forecast and uses EvaSuit.ComputeFill with the real outstanding supply debts. Other seats remain frozen. If the hatch or suit becomes unavailable after payment, the occupant stays frozen and a warning appears.

The part template contains an OutOfOptionsCryotube keyed Cryostasis with a seven-second cycle. Both native override maps include the nested Template and SaveData types. ModuleList.CreateModules installs a ModuleStateful and StateUpdater commits state. The stock IVASeatData owns crew assignment. OutOfOptionsCryotubeData stores the matching sleeper name and the Pattern byte. Seal picks Classic, Reach, Brace, Catnap or Flip once at boarding. Missing and unknown patterns load as Classic. Mismatched or empty seats never get protection. Protection starts at contact and ends at the EVA handoff. A save made while the arm reaches leaves the kitten on EVA. Saving between contact and EVA handoff restores the protected pose. Saving after handoff records a normal EVA and an empty pod. No sidecars or external roster.

The seated kitten remains assigned to its vessel in the stock roster. Stasis comes from the matching seat and saved sleeper. StasisStatus.IsFrozen resolves the assigned vessel and checks its cryotubes. KittenConditionUi.Format appends Carbonite in cyan for sleepers and retains the original health severity and tooltip. The roster, crew portrait and life support panel share this result. SeatPicker.AppendSeatName uses Cryotube for the single berth. The part keeps its full name in the editor. No custom health value is written.

# Crew cameras and transfers

KSA 6121 uses every IVASeat for first-person cameras, including empty seats. CrewViews.cs runs after IVAController.OnSwitchOn and a handled OnKey. When KSA picks a cryotube it advances in module order to the next ordinary seat, wrapping once. Entry aligns to that seat's axes. Cycling preserves KSA's look controls and key binding. A vessel with only berths returns to orbit through its own viewport. No seat is removed from the vessel, roster or save.

CrewPortraitPanel.Update still selects and scrolls the two visible occupants and applies the player's field of view. Once the suit disappears at 80% of the cycle, PositionFaceCam uses a lens in part coordinates at (0.27, 0, −1.33) looking along +Z with +X up. It follows the vessel without taking control. This bypasses the hull test that would place the camera behind the carbonite. The portrait viewport renders the actual Imprint mesh and lighting. IVASeat.UpdateSeatedRenderable skips the seated character in portrait views only while that matching sleeper's relief is visible. Below the same threshold on thaw the usual face returns. Ordinary crew, unsealed assignments and EVA cameras keep the stock path. No extra render target, portrait texture or saved pose is needed.

Both CrewPortraitPanel and LifeSupportWindow use SeatPicker.DrawButton. The stock picker enables Move if Vehicle.FindEmptySeatsInZone returns any free seat and the kitten is capable. A spare seat could therefore light up Move even though Vehicle.MoveCrew already rejected the transfer. Simulation.cs clears the returned scratch list only for a frozen source. That disables the button and leaves an already open picker with no targets. The independent MoveCrew guard still returns Incapacitated for direct requests until EVA handoff. Neither check depends on the current system or game rules. Radiation controls the two dose lines and LifeSupport controls the condition line.

For awake sources, remove all cryotubes from the same scratch list and preserve the other seats in order. Direct moves into a berth return SeatTaken even when it is vacant. An existing awake occupant can still leave. Do not change the editor, vehicle XML or the rules for restoring assigned kittens.

KSA also has two in-flight boarding paths outside Move. KittenEva.CheckDoorSeat refuses a hatch aligned to a cryotube. An unaligned hatch uses Vehicle.GetFirstAvailableSeat for the preview and Vehicle.AddCrewToFirstAvailableSeat for the actual assignment. Both skip berths and return no seat if all ordinary seats are full. This also applies to automatic first-seat placement on a vessel with cryotubes. The capture arm calls KittenEva.BoardVehicle directly at contact with its own aligned hatch. That path uses Vehicle.AddCrew and still runs KSA's suit return and roster logic.

# Electrical charge

Set FreezeJoules and WakeJoules on OutOfOptionsCryotube. Defaults are 100 J and 50 J. Zero disables a cost. Invalid or negative costs use the defaults. The panel checks the connected batteries through PartTree.ElectricalCircuits. Both entry points recheck the full cost after eligibility checks. PowerManager.Consume can draw a partial amount, so TrySpend only commits Battery.StateUpdater on success. A failed request leaves the tube and batteries unchanged.

KSA saves the battery charge. Retrieval spends its energy when the arm starts even if the target escapes. Wake spends its energy before thawing. A save during thaw before handoff restores a frozen passenger and the spent charge, so another wake will need power. Empty and sealed chambers have no continuous load or electrical update loop.

# EVA retrieval

The part popup and details window share the same ImGui selector as the Mods panel. CycleButton uses the full available width and ConsoleStyle.FrameHeightPx. ConsoleWidgets.PrimaryButton is gold when ready. When blocked, BeginDisabled suppresses activation and a DangerU32 border stays visible around the disabled widget. The EVA combo spans the row with a hidden ##eva ID. For a selected kitten, show the first failed eligibility check in ConsoleStyle.Danger above the disabled button. Missing selections use a muted prompt. Use the same result for the warning and enabled state. CheckWake polls the native hatch, suit supply and health gate plus available charge only while drawing the controls. Wake repeats validation before payment. The transient selection is per tube. Inspect measures the suit waist relative to the glass in the chamber's rotated frame. The front is local −Z. With forward distance d > 0, the allowed offsets in metres are ±(0.85 + 0.65d) vertically and ±(0.55 + 0.65d) laterally. The straight-line limit is 15 m inclusive. No obstacle raycast or collision simulation is performed for the arm.

**Show capture cone** toggles a cyan wireframe for that chamber. The native OutOfOptionsCryotubeData ShowCone attribute defaults to false when absent. The same local glass position, flare and reach drive both the test and the outline. Each edge ends where it meets the 15 m sphere. Two guide arcs cross at the farthest point. The renderer caches the lines in metres, compensates for part scale and draws them through Program.GizmosRenderer in the main flight view. Physical objects and terrain can hide the lines.

The left hinge swings 155° from closed. The side edge of the guide runs at 90° + atan(0.65), about 123° from closed. Both the frame and pane reach full travel by 12.5% of the sequence, before the arm extends, and remain there through docking at 32%. On wake they follow the same curve backwards. Keep nearby suits and hardware clear of the door sweep.

Both accepted operations call FocusChamber once after payment. The main viewport enters Orbit mode, follows and controls the tube's owner and uses the same OrbitView.OffsetPart as the stock Focus Camera menu. The sightline comes from the glass normal with a small offset above and to the gripper side. Choose the most upright of Chase, Surface and Stars by comparing the frame's up axis to local +X, with a 0.08 bias toward Chase. Orbit cameras have no independent roll, so a tilted mount can still look tilted. Use the suit position, part scale, aspect ratio and vertical field of view to frame the reach. At 26.6% of retrieval, ease closer only if zoom and pivot are unchanged on the selected host. The snap seeds the controller's pivot, angle and distance springs. It adds no camera tracking loop or save data. Ordinary orbit input remains available.

During wake the KeepView transpiler branches over the camera and control section of EVADoor.SpawnEva only when the exact seat belongs to a waking tube inside CheckingExit. It preserves the stock crew removal, resource payment and final tree update. Find the suit by passenger hash in Universe.CurrentSystem.All, independent of the controlled vessel. Do not switch to the suit and immediately switch back. The game clears held controls on an actual control change. A player who selects another vessel during thaw keeps that choice on release.

InputEvents.ApplyInputEvents advances the sequence after stock input. During extension, check the original EVA, its eligibility, the hatch and the berth each frame. Only one tube can claim a given EVA. At 20% call KittenEva.BoardVehicle for stock suit recovery, crew assignment, camera and control. The seated avatar then interpolates from the captured waist pose to the centre of the opening before settling inside. The arm follows the same waist transform. PartTree.UpdateRenderData uses SplineCurve.BuildSamples and SplineRenderer.AddTube as in FuelLinkList, with our own material atlas and two curling fingers. The shaft uses 40 samples and each finger uses 16. The full arm submits 1,380 triangles. The arm and cone each skip submissions outside their reach bounds. It creates no fuel link.

During thaw the arm drops beside the visor along the outer rail. The fingers brace the side of the suit before the push. With the door fully open, the animated waist and arm tip follow the same eased path from Docked to Contact. At Contact the hatch creates the playable EVA. The empty arm retracts from the saved hatch position to its port by ReachStart. It never follows or moves the released kitten. A failed handoff cancels the animation without a reel sound or wake chime.

# Simulation

The Harmony transpiler substitutes a seat lookup only in the five methods listed in [the upgrade map](../../../docs/upgrade-ksa/mods/carbon-nite-nite.md). This preserves other crew, EVA suit wearers, fuel stores and seat capacity. The outer vehicle statistics loop skips a sleeping passenger, including pilot credit. Settle existing radiation decay and supply recovery once. Advance the two health timestamps while frozen to avoid both passive recovery and catch-up damage. Reset stale radiation forecasts. Native mission elapsed time continues. KSA 6121 has no separate biological age counter.

# Model and cycle

Blender uses metres with the mount at Y=0 and glass facing −Y. The shell measures 1.425 m across the fittings, 1.898 m tall and 1.042 m deep. The design allows for an approximately 0.81 m helmet. The 165 kg shell has a fixed box collider. The moving door needs clear space but carries no separate collider.

The hull, door, pane, lamps, roller, two foil surfaces and four frost strips share a material atlas. Both atlas sets retain 2048² diffuse and BC5 normals, with 1024² packed occlusion/roughness/metallic maps. BC4 emission uses 1024² for the main atlas and 512² for the poses. Masters for these two sets stay at 2048².

The moving arm uses a separate CNN_Arm material. Run art/arm.py before encoding to build seamless 256² diffuse, normal and ORM masters. The upper strip has four gunmetal ribs per 208 mm and the lower strip repeats chipped red paint over bare steel every 115 mm. Each strip uses 240 × 112 pixels with eight wrapped pixels on each edge. Spline.frag treats tint alpha as added self-light. Use white RGB with alpha zero to light the curves from the scene. No added mesh or emissive texture is needed.

The continuous chamfered shell reaches the stack planes. The sides, top and bottom have no extra cover plates. The rear bevel overlaps the shell to seal the joint. art/steel.py generates satin steel, dark fittings and liner finishes. Face proportions determine the UV patch aspect so wear keeps its shape. The eleven ribs share one region, with sparse suit rubs and boot scuffs that vary across the backrest.

The raised kitten is a 35 × 57 grid sampled from the same height field that supplies the detail normals. The kitten looks left across a twisting torso. The high paw on the right reaches roughly 7 cm closer to the pane than the low paw. Independent crease fields radiate from the paws, boots, head and hip. The four alternative reliefs share a second 2048² atlas. Each is an unplaced template. Animation.cs swaps the Imprint instance model before batching and invalidates render membership only on a change. Hidden relief and frost pieces share the tiny dot mesh. The full near assembly has 7,998 triangles. The attached models have 2,918 when vacant, 7,914 when frozen nearby and 4,130 when frozen at distance, before the display adds two per lit dot. The far relief uses 18 × 29 vertices with normals sampled from the full relief. Its four frost strips total 160 triangles. The equipment plate uses the approved D8 artwork and the rover plate proportions.

The animation advances in player seconds. Nine native 2D one-shots use SfxChannel with SimSpeed Ignore. Times below are relative to the start of each seven-second cycle.

Both voice files use 75% of the previous linear gain. CNN_Love_File is 0.5775 and CNN_Know_File is 0.75. Keep GameAudio.Play2DSound at unity and apply the gain only in the SoundFile XML. Mechanical cues use their own gains.

| Time | Trigger | Sound |
| --- | --- | --- |
| 0.000 s | Door opens | Hinge creak |
| 0.875 s | Arm extends | Air swish |
| 1.400 s | Boarding succeeds and the reel pulls in | Light ratchet clicks under “I love you” |
| 2.240 s | Door closes | Hinge creak |
| 3.086 s | 624 ms before the foil roll | “I know” ends 200 ms into the roll |
| 5.040 s | Foil pulls tight | Pressure release |
| 7.000 s | Freeze completes | Rising chime ending on the same two high notes as the wake chime |
| 1.120 s after wake starts | Frost clears and foil releases | Air rushes back into the chamber |
| 3.850 s after wake starts | Door opens | Hinge creak |
| 4.760 s after wake starts | Arm pushes the suit out through the open door | Air swish |
| 5.600 s after wake starts | The kitten exits on a separate EVA while the vessel remains selected and the empty arm retracts | Ratchet clicks |
| 6.125 s after wake starts | Arm stowed and door starts closing | Wake chime and hinge creak |

The reply waits at least 0.97 s after contact on short custom cycles to keep the lines separate. Wake reuses the hinge, swish and reel sounds without repeating the dialogue. Loading a save plays no cues. Adjust relative levels on the SoundFile entries in CarbonNiteNite.xml.

PartTreeRenderData.EnsureBuilt poses the subparts before batching. IVASeat.UpdateSeatedRenderable uses the roster character in a standing pose on the controlled vessel. The pane and frame pivot together, then the helmet retracts, the roller descends, the sheet draws back into relief and four frost bands spread in from the window seal. The foil unrolls at local Z −0.910 m, then settles at −0.567 m behind the four light strips. The relief projects up to 0.223 m toward the glass at −0.979 m, leaving about 0.189 m at its closest point.

Two blue spotlights on the upper and lower rails aim toward the centre and 15° into the chamber. The inner and outer half-angles are 0.24 and 0.94 radians. KSA handles the transition between them and the distance falloff over 1.45 m. Both belong to the Lights subpart and use the same visibility gate, so a vacant tube submits neither light. Below 56 pixels projected height the lights turn off and a sealed pod uses its far mesh on the next build. At 76 pixels both return. Each viewport culls lights separately. Only the main viewport selects meshes. Keep the sealed depth in Animation.cs and the Frozen study in art/model.py aligned.

# Dot-matrix display

At contact three 7 × 7 hearts pulse twice for the 961 ms “I love you” clip. The panel caches their 102 lit dots and varies only the emissive color. It resumes the current phase label when the clip ends, usually SEALING. The hearts never appear during thaw.

The upper bezel holds a 64 × 9 grid on a 9.2 mm pitch. Each 5 × 7 glyph has one blank column after it and dark margins above and below. Ten characters fit. Longer labels scroll in player time with a pause at both ends. The uppercase font includes digits and a small punctuation set. Unsupported characters show a question mark.

The display takes its name from the native occupant. The EVA selector temporarily previews a name in amber while open. Readout.Cycle handles the brief start flicker, GRABBING, SEALING, a sweep over the decorative −196°C reading and the THAWING pulse. The steady lights are red for VACANT, cyan for the frozen name and amber for an awake passenger. No display state goes into XML.

CNN_Dot_Visual supplies one two-triangle mesh and the existing emissive atlas. The main flight view batches lit cells of all visible panels through the same PartModel. It skips back faces, offscreen panels and text below roughly five pixels high. Each visible tube lazily caches the lit coordinates until the label or scroll offset changes. Static poses skip subpart writes. The renderer only updates instance transforms and colors, with no per-cell lights, part modules or runtime texture uploads.

# Authoring

The approved off-white cake stencil lives in art/cake-mask.png. During authoring, art/liner.py blends it onto the original steel in linear color, raises roughness and reduces metalness under the paint. The rotated island fits beside the indicator swatches above the glass in tile 7. Only the eleven rib fronts and their bevels use it. Keep the swatches in the first 48 columns and the eight-pixel gutter around the liner. No extra game textures or geometry are needed.

Run from the repository root. The original production environment uses Blender 5.3 and Python 3.12 with NumPy, Pillow, Arial Bold and Consolas Bold. The Python scripts in art regenerate the masters. The Blender scripts run with background, factory startup and Python exit code 1.

1. Generate the five studies as described below and run art/pack_poses.py in Python. Then run art/model.py and art/inspect_library.py in Blender. The model script rebuilds Library.blend from scratch.
2. Run art/review.py in Blender with arguments `-- mods/carbon-nite-nite/art/showcase.json --output artifacts/showcase/carbon`. The wrapper approximates transmission because the default showcase shader treats glass as opaque.
3. After design approval, run art/export.py in Blender and art/encode.py in Python with the Blender install directory as its argument. This writes one GLB, eight UASTC KTX2 textures and their metadata.
4. Build Release, validate the stage and run the [game tests](game-tests.md).

## Pose review

In the art directory, run `python finish.py --review-boots` for Classic, then `python poses.py Reach`, `python poses.py Brace`, `python poses.py Catnap` and `python poses.py Flip`. Each study uses a 35 × 57 relief grid and its own residual normal and material maps. The boot shape comes from suit_boot.py. The revised set uses one continuous paw outline from foil_paw.py and round eyes without pupils. In foil_face.py the eye rims have a shallow, rounded groove. The open mouths use a 35 mm depression with a soft lip that keeps the metal surface visible. Catnap folds its raised forearms over its chest. All five poses are upright. Running finish.py without flags overwrites the base masters with legacy artwork. Run pack_poses.py after generating the five studies to restore the approved masters.

Run pose_review.py in Blender 5.3 with the background and factory startup options. It reads the linked Frozen assembly and generates Four-poses.png, Five-poses.png and a packed Carbon-Nite-Nite-Poses.blend in artifacts/cryoposes/soft-foil. The display labels identify poses for review. The scene uses studio lighting, approximate glass and two blue rail lights. The game continues to show the occupant name.
