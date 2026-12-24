---
type: Validation Guide
title: Testing Influenced in the game
description: The harness layer, bridge commands, test logos and vehicles, and what each scenario checks (branding, window, dialogs, lighting, sun glare, profiler, vehicle editor, game saves, coverage, GIFs).
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-08T18:20:36Z }
status: stable
---

# Harness layer

`mods/influenced/ksa-agent.json` builds `Influenced.slnx`, deploys `artifacts/stage/influenced`, copies
`tests/game/logos` to `<instance>/influenced-test-logos` and `tests/game/gifs` to `<instance>/influenced-test-gifs`, and installs `tests/game/vehicles` (`simple-capsule-1`,
small; `flexo-1i`, large; both copied from sky-fawkes; `zimple`, a capsule core with two radially attached solid
boosters, from the owner).

```sh
harness/ksa-agent --mod influenced launch --build
harness/ksa-agent --mod influenced run branding
harness/ksa-agent stop
```

(On Windows: `cmd /c "harness\ksa-agent.cmd --mod influenced ..."`.)

# Bridge commands (`src/Game/AgentCommands.cs`)

| Command | Does |
| --- | --- |
| `influenced.state` | `shape` (worst drawn-size error and corner skew over live logos; each logo's `drawn` size), data folder, settings, brands and logos (`logoCount`), `gameProfiler` (the profiler rows: registered, recording, and per row its last and average ms), window (`windowVisible`, `windowTab`, `windowRect` and `ui`, the centre of every button-row button by label without
spaces, both in game-window pixels as `ui.pointer` takes them; `thumbnails` on the GPU, `thumbnailsInView` asked for in the last frame), place mode (`placingActive`, logo, pose, hovered vessel, `replacing`: the id of a logo being placed again), `highlighted` (the logo tinted red this frame), `logoPaneOverflow` (pixels the Brands tab's logo pane reached below the window body; 0 when it fits), the Vessel tab's first rows in `ui` as `vesselRow<i>`, `vesselEdit<i>` (animated logos) and `vesselRemove<i>`, and the open Edit row's `vesselAnimate`, `vesselConfirm` and `vesselCancel`, `loadingImages` (logos whose image is still being built), `imageCacheFiles` (built images on disk), `placing.image` (the placed logo's image state, Loading while it builds), `currentBrand` (`name`, `logoCount`; check a test brand through it, not `brands.0`, since the built-in RocketWerkz sorts among them), every placed logo (`placedCount`, `liveCount`, `logosByVessel`; per logo also `hidden`, `position`, `treePath`, `image` (Ready, Loading, Missing, Failed), `frames`, `frame` (the one drawn), `animate`, `speed`, `previewing` (an Edit being tried), `atlas` (its size), and `screen`: its centre in game-window pixels, to aim `ui.pointer` at a hull), `editor` (`open`, `design`, `parts`, `logoCount`, `liveCount`, `dropped`, `logosByPart` by editor part id, its `logos` with editor `partId`, `hidden`, `width`, `rollDeg`, `position` and `screen`), last auto-brand message, `lastDesignEvent`, `lastSaveEvent` (the last game save, load or new world: "Saved N logo(s) with the game save.", "Loaded N ...", "World replaced."), renderer error |
| `influenced.setup` | creates a brand and copies a folder of PNG and GIF images into it (a relative `imageDir` is under the game's user-data folder); sets current brand, auto apply, level, size, window, its `tab` and `windowPos` (top-left corner, so a scenario can move it clear of what it photographs) and `thumbScale` (Thumb Size in font heights); `copies` makes a big brand, `removeBrand` cleans one up, `touchImages` marks the brand's images as changed so the next use builds them again |
| `influenced.brand` | auto-brands the controlled vessel now, or the editor's craft while the editor is open (`level`, `brand`, `seed` for a repeatable layout); returns `placed`, `ms` and, for influencer, `timings` (scan, plan, place) |
| `influenced.coverage` | how much of a craft's hull its logos cover: `coverage` (inside a logo box, facing it by 0.2, the shader's cutoff), `solid` (middle 80%, facing by 0.4), `samples`, `rays`, `scanMs`, per whole part `parts` and the least covered part of 100 samples or more, `worstPart` (`vehicle`, `parts`) |
| `influenced.clear` | removes the logos of one vessel or of all |
| `influenced.place` | starts place mode with a logo, as clicking its thumbnail does (on the editor's craft while the editor is open) |
| `influenced.key` | sends a key press and release through `GameSettings.OnKeyAll`, so the real key hook answers (`ui.keys` only reaches ImGui) |

`ui.pointer` moves ImGui's pointer, and the game copies it into `Cursor` every frame, so it aims place mode's
ray. Its `click` places the logo.

# Test logos

`tools/make-test-logos.py` writes a wide pink banner, a tall blue tower and a square yellow badge. Each has an
up arrow and a white stripe on its left edge, so a picture shows which way a logo is turned and whether it is
mirrored. Oversized logos show their middle, which here is the white arrow: on the influencer level a large
vessel looks pale with these logos, not with real ones.

It also writes `tests/game/gifs`: `big-spinner.gif` (640 x 640, 32 frames, slow enough to build that the Loading hint can be photographed),
`spinner.gif`, 192 x 192 with 12 frames of 80 ms, a disc whose hand turns a
twelfth and whose colour steps round the colour wheel each frame (so a photograph shows which frame is drawn),
transparent outside the disc; and `still-gif.gif`, a single-frame checkerboard. The GIF encoder (LZW) is in the
script, standard library only.

# The gifs scenario

`run gifs` (138 checks, passed 2026-12-09) on the small capsule with a fresh brand of the three GIFs. First
`touchImages` marks them changed and `big-spinner.gif` (640 x 640, 32 frames: a 3888 x 3888 atlas built in about
1 s) is picked: place mode reports `placing.image` Loading, a click then places nothing and place mode stays on
(photographed with "Loading." in the key panel), and it turns Ready a few seconds later. Then the spinner placed
by hand builds in the background and is `Ready` with 12 frames (a 600 x 800 atlas) and a cache file on disk;
photographs a moment apart show different frames. The Vessel tab's EDIT opens the row (`previewing`); With the row open and the spinner playing, 300
profiler frames measure 0 bytes a frame for the logos, the draw and the window (pointer resting on Animate, so the
row is highlighted and its tooltip shows; the Profiler window opens over the rest of the Influenced window, so
anything under it is not what gets measured). The pointer rests there 3 s before the profiler opens: in a fresh
game session the first showing of the row and its tooltip allocates once (about 6 KB, read as 18.7 and 21 bytes a
frame when it fell inside the 300 frames), and a run in a session that had already drawn them read 0 without the
wait. `bridge.wait` counts frames, and the bridge drops to 4 fps when idle, so wait by `sleep` for long pauses. Animate
off shows frame 0 while the logo's own `animate` stays on; Cancel ends the preview; a second Edit with Animate off
and Confirm sets `animate` false. The still GIF is `Ready` with one frame. A game save and load bring the spinner
back paused, its image straight from the disk cache. The scenario rests the pointer on each control a few frames
before clicking: a click sent in the same frame as the move can miss an item that `AllowOverlap` shares with the
row's selectable (the first Edit click still landed, the second after Cancel did not).

# The branding scenario

`tests/game/scenarios/branding.json` flies each vessel at 2.5 km, 120 m/s, in daylight and held still. It checks
and photographs these, side and far side:

* the capsule at tasteful (exactly 1 logo, live), re-branded tasteful twice (`influenced.brand`'s `sameLogos`
  must be false each time: the logo changes), tacky (more) and influencer (14 or more);
* place mode: hovering the capsule, A twice (roll 30), W (flip top to bottom) and E (bigger) through the key hook,
  with the key swallowed; a click places one non-automatic logo and ends place mode; Esc cancels;
* flexo-1i at tasteful (exactly 2) and influencer;
* Auto apply on (tacky) followed by a launch: the new vessel is branded.

`tests/game/scenarios/scaled-parts.json` brands flexo-1i (sub-parts scaled up to 11.8 x 2.2 x 2.2) at not
tasteful and influencer, then checks `influenced.state`'s `shape`. It reports the worst drawn-size error and the
worst corner away from 90 degrees over every live logo; both must be 0. Before the fix they were 2.46 (a logo
drawn 3.5 times too big) and 0.9 degrees. Last run 2026-12-08: 23 of 23 steps passed.

Last run of branding 2026-12-08 on build 5949 (Windows, AlexPC): 104 of 104 steps passed (the re-brands went wide banner, tall tower, wide banner). On build 6067 (2026-12-11) every scenario in the [6067 review](ksa-6067-compatibility.md) passed, with MSAA off and with MSAA x2.

On build 6121 (2026-12-24, Windows) every scenario passed on `low`: lighting 48 steps, branding 104, backlit 25,
editor 153, editor-place 104, scaled-parts 23, saves 37, window 46, dialogs 51, gifs 138, reorder 79,
influencer-coverage 34, vessel-tab 78 and game-profiler 74; on `high` lighting, branding, backlit, scaled-parts
and editor. Two depend on what ran before: `vessel-tab` in the same game after `scaled-parts` hovers the Flexo
left at the same place, and `game-profiler` finds the first row scrolled out of the list when `reorder` or the
like left it so. Run both with a fresh game.

Built-in brand, checked 2026-12-09 by hand: a new instance (`--instance influenced-fresh`, then removed) started
with RocketWerkz as its only brand, all 56 logos listed and `InstalledBuiltInBrands` saved; after deleting it
(`influenced.setup` `removeBrand`) and restarting, it stayed in `.trash` and was not copied back. The default
instance, which already had brands, got it once on its next start. Branded at tacky and influencer on flexo-1i, its
logos draw. The unit check `BuiltInBrandsInstallOnce` covers the same rules without the game.

`tests/game/scenarios/window.json` shows the interface and photographs each tab: Brands with the test brand, then
a brand of 120 logos (at most 40 previews may be in view; last run 33), Vessel (the controlled capsule
selected, its logos listed) and Settings, plus the biggest previews (Thumb Size 14 font heights: the pane still ends inside the window and the window keeps its height). Last run 2026-12-09, in the console style: 46 of 46 steps passed. Thumb Size was dragged by hand to 60 and 269 px (saved and
the grid resized). The
right-click menu, the Vessel buttons, Settings controls, place mode from a preview and Open Folder were also
driven by hand with `ui.pointer` (pixels read from a `shot --ui` picture) and `ui.keys`, all working.

`tests/game/scenarios/dialogs.json` drives Create Brand, Rename and Delete with the mouse alone, as a player would:
it reads each button's centre from `influenced.state`'s `ui` map, types with `ui.keys` and clicks Confirm. A
`ui.pointer` click needs `x` and `y` on the same call. It guards the bug where a clicked Confirm read an empty name
(only Enter worked): with the fix taken out it fails at the first check. Last run 2026-12-09, with the console-style
modals: 51 of 51 steps passed.

Smooth lighting, checked 2026-12-09: logos on curved parts showed the hull's triangles as flat bands, because the
decal shader lit them with a per-triangle normal. They now take the game's pre-pass normals
(`shared/ProjectedDecals/README.md`). The same 48 RocketWerkz logos on the small capsule, photographed with the old
and new build from the same camera, went from banded to smooth, and now also show the hull's panel ribs. Lighting
48/48, branding 104/104, editor 153/153, window 37/37 and profiler 70/70 (0 bytes a frame) passed after it; the
first profiler run caught 40 bytes a frame from `NormalTextureForSampling`, now looked up once. Since KSA 6067 the
normals are the g-buffer's and `NormalTextureForSampling` allocates nothing, so it is read every frame
([6067 review](ksa-6067-compatibility.md)). Since KSA 6121 a logo's sun is also shadowed by the game's screen space
shadows, as the hull's is.

`tests/game/scenarios/lighting.json` brands the small capsule at Influencer level and photographs it at noon from
the sunny and the shaded side, at sunset, at dusk and at night. The logos must take the hull's light: dark with it
after sunset, lit by the sky (not black) on the shaded side. Judged from the pictures. Last run 2026-12-09: 48 of
48 steps passed; the same run with the old shader showed the logos glowing at full brightness at sunset and dusk
over a black hull, and flat black on the shaded side at noon.

`tests/game/scenarios/backlit.json` stands the zimple rocket on the Moon with the sun low in the west and
photographs its shaded side with the sun just beside it and right behind it, branded and then bare from the same
cameras. The sun's glare and lens ghosts must lie over the logos as over the hull. Judged from the pictures.
Checked 2026-12-09 against a screenshot of a backlit rocket where the logos stood out of the glare: the decal pass
ran after the game's sun bloom and painted over it. With the pass moved before the bloom, the same cameras (also
with MSAA x2, SSAO and PCSS shadows on) show the glare over the logos as on the bare hull; in starlight the white
of a logo is about a third brighter than the white hull (10 against 8 of 255), the paint's own contrast.

`tests/game/scenarios/game-profiler.json` checks the profiler rows with 48 logos on the small capsule and the
Influenced window open: nothing records while the Profiler window is closed; opened for 300 frames
(`KSA.ProfilerUi.ToggleWindow`, as its menu item does) every row has taken time; then each tab is shown for 320
frames (longer than the ~300 frames the profiler keeps) and the logos, draw and window rows must allocate 0 bytes a
frame; closed again, recording stops. Last run 2026-12-09: 70 of 70 steps passed (frame 0.023 ms, logos 0.022,
window 0.068, draw 0.008, GPU 0.062; 0 bytes a frame on the Vessel, Brands and Settings tabs).

`tests/game/scenarios/editor.json` covers branding in the vehicle editor and designs that keep their logos
([Branding in the vehicle editor](vehicle-editor.md)). It loads `simple-capsule-1` into a new craft, brands it
at Influencer (48 logos, all drawn), saves it as `influenced-editor-test`, and launches that design with
`vehicle.spawn` with Auto apply on: the vessel must wear exactly the 48 design logos. It then opens that vessel
in the editor (the 48 come along, none left on the vessel, and go back on exit), loads the design into a new
craft (48 back from the save) and launches from the editor. Then part edits on a fresh load, with
`editor.edit`: a reroot onto the fuel tank keeps all 48 logos live; detaching the parachute bay removes its logos
and only those; the trimmed craft is saved; deleting the capsule removes its logos, and `Undo` (through
`reflect.call` on `Program.Editor`) brings the capsule back without them; the trimmed design then launches with
exactly the logos it had when saved. Last, on another fresh load: moving the tank, turning the capsule and the
parachute bay keep all 48 logos live, and that design launches with all 48; turning one parachute-bay door
(a sub-part) removes the bay's logos and only those; scaling the tank removes the tank's. Pictures are of the
launched vessels, because the game takes no screenshots in the editor. Last run 2026-12-09: 153 of 153 steps
passed.

To see the editor itself, grab the game window with Win32 `PrintWindow(hwnd, hdc, 3)` (`PW_RENDERFULLCONTENT`):
it reads the window's own content even when something covers it, after `ui.set {"visible": true}`. A desktop
grab (ffmpeg `gdigrab`) shows whatever is on top of the game instead.

# The influencer-coverage scenario

`tests/game/scenarios/influencer-coverage.json` spawns zimple on the pad, brands it at influencer with seeds 1 and 2
(RocketWerkz) and measures it with `influenced.coverage`: at least 92% covered, 85% solid (seed 1) and every part of
100 samples or more at least 50% (the engine bells are the least covered, about 61%), planned in under a second.
Last run 2026-12-09: 34 of 34 steps passed; seed 1 covered 96% (90% solid) with 128 logos, scan 180 ms, plan
4 to 35 ms, place 37 ms (257 ms the first time, uploading images). The same rocket with the old cylinder plan
measured 69% (56% solid) on average over seeds 1 to 5.

# The Vessel tab scenario

`run vessel-tab` (78 checks, passed 2026-12-09) on the small capsule with one Tasteful logo, the window moved to
the left: pointing at the logo's row makes it `highlighted` (photographed: the banner tinted red); clicking the row
starts placing it again with the logo `hidden`; Esc unhides it at the same position and size; a second click on
the row and one on the hull move it (same id, width and turn) and bring the window back; the yellow X removes it.
The scenario also checks that the moved auto logo is still auto: Remove Auto clears it. Measured on the
photographs, the highlight turns the banner's white (255, 255, 255) to (255, 167, 164) and its
pink (255, 101, 180) to (255, 65, 114), about what a 25 % red overlay on the screen gives.

`ui.pointer` moves are held only until a real mouse moves over the game window, so leave the mouse alone (or off
the game) while a scenario points and clicks. `game-profiler` also rests the pointer on the first row while it
measures the Vessel tab, so the highlight and the row tooltip are counted (0 bytes a frame, 2026-12-09). When the
pointer is moved away meanwhile it stops at `vessel.highlighted` is 0 (once in a fresh game on 2026-12-24, cause not seen; five other runs passed).

# The reorder scenario

`run reorder` (79 checks, passed twice in one game 2026-12-10) on the zimple rocket branded at Influencer (128
logos): it wheels the list back to the top first (the table keeps its scroll between runs, so a second run would
otherwise point at a row scrolled out of view), drags the first row down two rows with `ui.pointer` `down`, moves and
`down: false` (checking that the dragged logo is `highlighted` meanwhile, and that letting go does not start
re-placing), drags it back up, then holds it below the list for 3 s: it ends about 40 rows down with the list
scrolled to keep it at the bottom edge (photographed).

# The editor-place scenario

`run editor-place` (104 checks, passed 2026-12-10): `simple-capsule-1` loaded into the editor with one Tasteful
logo, whose `screen` point is the aim. Place mode there hovers `<editor>`; the pointer moves there with `game` (so
the editor's own hover finds the part, `Editor.Highlighted`), and a real click (`down` true, then false five
frames later, both with `game`) adds a non-automatic editor logo on a craft part, while the part under it is not
picked up (`Highlighted.Grabbed` false) and the editor's selection stays empty; Esc ends place mode. A plain
`click` reaches ImGui only and would not have caught the editor acting on the release. Then the Vessel tab's row for that logo highlights it, a click on the row starts placing it again
(hidden), Esc keeps it, and a second try with A (15 degrees) and a click on the hull moves it, same id and width.
The craft then saves as `influenced-editor-place` with both logos. The game takes no screenshots in the editor;
a `PrintWindow` grab (above) of the harness game's own window showed the preview on the capsule. Grab by the
harness's `gamePid` (`ksa-agent status`): Alex may have his own game open, and its window has the same title.

# The saves scenario

`run saves` (37 checks, passed 2026-12-09): with flexo-1i spawned, a game save with no logos writes
`influenced.json` with none (`lastSaveEvent`); Tacky branding then a second save writes every logo; loading the
first save leaves 0 logos, loading the second brings every one back live on vessel `T`, and loading the first again
clears them. Saves are named `influenced-test-bare` and `influenced-test-branded` in the instance's `saves/`.

# Quitting

No scenario can see the game's exit. After a run that drew logos (`lighting`), `ksa-agent stop`, then look in
`.harness/runs/<instance>.stdout.log`: `0xC0000005` must not be in it.
