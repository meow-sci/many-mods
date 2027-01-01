# Authoring EVA Actions in Blender

Open the generated **KittenEva-Studio.blend** in Blender 5.3 and press Space. Select **EVA**
for the full body rig or **MMU** for the jetpack. In the Action Editor, choose an Action from the
dropdown. Set the timeline range to its keys when previewing another clip. The supplied game art
stays local. The tracked **Windmill Floss.blend** robot provides a lightweight test rig.
The Windmill Floss Action animates 31 joints, including the fingers.
Frames 1–150 play at 30 fps, with a matching key at 151 for exactly five seconds between endpoints.
`motion.py` repeats a 75-frame phrase twice. Both hands circle together in front of
the suit, rising to the lower helmet rim and returning to the low point. The kitten
tips its head back and bends its elbows for clearance. The shoulder blades slide,
but the upper arms, forearms and gloves keep their original lengths. After each circle
one hand passes behind the waist and the other stays in front. Both swing back out
before the circle reverses and the other hand goes behind. The hips counter the swing
and the knee solve keeps the feet planted.

| Action markers | Right hand behind | Left hand behind |
| --- | --- | --- |
| Low | 1 | 38 |
| Rise | 5 | 43 |
| Crest | 10 | 47 |
| Fall | 14 | 51 |
| Low again | 18 | 56 |
| Out | 22 | 59 |
| Thread | 28 | 66 |
| Return | 35 | 72 |

## You can't C me

The adjacent **You can't C me.blend** contains just the approved Action. In the character
project, use **File → Append**, open that library, and select **Action → You can't C me**.
Select the EVA armature and choose the new Action. Use frames 1–433 for playback. Frame
434 closes the loop. Set the scene frame rate to Custom with FPS 60 and Base
`60 * 7.224 / 433` to match the original 7.224 seconds. Switch back to 30 fps and Base 1
when working on Windmill Floss. Check the right-hand passes at frames 73 and 255 and
the open hand at 165. During each sweep the paw pads face the visor and the glove panel
faces the viewer. Keep the roll in the upper arm and forearm as the hand rises.
Compare frames 73 and 79 to check the wrist stays upright through a reversal. Export the active Action to `mods/dance-party/lib/You can't C me.eva`.

## Dab and Griddy

Each `.blend` library contains one Action without game art. Append **Dab** or **Griddy**
to a fresh character project and assign it to EVA as above. Use 30 fps for Dab and 60 fps for Griddy with Base 1
and disable **MMU geometry** to match Dance Party. The last key repeats the first
pose and stays outside the playback range.

| Action | Playback | Closing key | Poses to inspect |
| --- | --- | --- | --- |
| Dab | 1–60 | 61 | Wind-up at 10, diagonal reach at 18, helmet tuck at 20, release at 41 |
| Griddy | 1–228 | 229 | Alternate heels on 10 steps. Flare the elbows at 146, bring the signs together under the visor at 181, then drop into the opening backswing. |

For Griddy, preview frames 201–228 followed by 1–12. The paws should pass the hips and keep swinging back across the loop while the right heel comes forward. Frame 229 duplicates frame 1, so exclude it from playback.

The short arms reach the lower rim of the helmet. Keep the sleeve lengths unchanged
when adjusting the head tilt. Export each Action to the matching `.eva` filename.

## Moonwalk

Append the **Moonwalk** Action from **Moonwalk.blend** to **EVA**. Enable **MMU geometry**
with its arms retracted. Play frames 1–144 at 60 fps with Base 1. Frame 145 repeats frame 1.
Each 36-frame step raises one heel while the flat boot glides back. Scrub frames 19 and 55
to compare the two support feet. At frames 6 and 42 check that the trailing glove swings
behind the hip and outside the pack controls. Run `clearance.py` before exporting to
`mods/dance-party/lib/Moonwalk.eva`.

Leave the parent **Group** fixed for export. KSA moves the kitten backward on the ground.
If the stride changes, update the four 14.8 cm steps in `lib/GlideSpeed.cs` to match.

## Running Man

Append **Running Man** from **Running Man.blend** to EVA. Disable **MMU geometry** and
play frames 1–152 at 60 fps, Base 1. Frame 153 closes the loop. The four 38-frame steps
alternate knee tucks (1, 39, 77, 115) with flat landings (20, 58, 96, 134).
Both hands drop on the tuck and rise together as the boots separate. Check the feet
from the side, leave the parent fixed and export to `mods/dance-party/lib/Running Man.eva`.

## Roger Rabbit

Append **Roger Rabbit** from **Roger Rabbit.blend** to EVA and disable **MMU geometry**.
Play frames 1–132 at 60 fps, Base 1. Frame 133 matches frame 1. The elbows flare as the
boot crosses in front on frames 1, 34, 67 and 100. The hands swing down as the heel hooks
behind the planted leg, then the kitten hops to switch feet. Check both the front and
side views. Keep the parent fixed and export to `mods/dance-party/lib/Roger Rabbit.eva`.

## Export an Action

1. Save a copy of the project. Select **EVA**, then open Dope Sheet → Action Editor and duplicate
   the Action. Name the copy and enable Fake User. Turn on overlays with Shift+Alt+Z if hidden.
2. Pose and key the bones. Keep the rest pose, parent relationships and names intact. Key
   `Root_M` for hip movement. KSA owns the top-level `root` and vehicle motion. Set the Action
   range or use the first and last keys as endpoints. Only the selected Action is baked.
3. Run from the repository root. Substitute your file and Action names.

```powershell
$b = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
& $b -b 'artifacts/eva/KittenEva-Studio.blend' --python-exit-code 1 -P tools/kitten-eva/export.py -- 'My Dance.eva' --action 'Windmill Floss'
```

Omit `--action` to use the saved active Action. Match the first and last poses for looping.
Dance Party lists built-in animations only. To ship a new one, copy the exported `.eva` to
`mods/dance-party/lib/`, register a unique name and embedded resource in
[`Routine.BuiltIns`](../../mods/dance-party/lib/Routine.cs), rebuild and install the ZIP.
Select the new dance in **Mods > Dance Party > Wheel**. Use **Shift+E** on EVA to play it.
Audio is assigned separately and never baked into the animation.

## Build a character project from supplied assets

Use Python 3.14 with Pillow 13 for preparation and Blender 5.3 for the scene. Supply a Core-format
source folder containing `CharacterAssets.xml`, the referenced `Characters/` glTF, BIN and GLB
files, and `Textures/Characters/`. Keep local art and generated projects under ignored `artifacts/`.
Use a fresh output folder and a new blend filename for each import. These commands overwrite outputs.

```powershell
py -3.14 -m pip install --target artifacts/eva/python Pillow==13.0.0
$env:PYTHONPATH = (Resolve-Path artifacts/eva/python).Path
py -3.14 tools/kitten-eva/prepare.py ../../references/Content/Core artifacts/eva/prepared
& $b -b --factory-startup --python-exit-code 1 -P tools/kitten-eva/studio.py -- artifacts/eva/prepared artifacts/eva/KittenEva-Studio.blend
```

The default appearance uses the first texture set. Pass `--variant Siamese` or `--variant Tuxedo`
to preparation to change it. The importer remaps separate GLB tracks by node name before glTF
import, keeps original skin weights, packs textures and retains each imported Action with Fake User.
Select **EVA** to browse body Actions. The MMU arm has its own rig and Action. The exporter
targets body animation only. Helmet and visor are socket attachments. Blender previews PBR
materials, with approximate visor transparency. KSA's procedural fur, face processors, eye shaders
and locomotion blending are runtime effects.

Build 6121 has 242 body joints, 36 XML-listed body Actions and two more takes in the
older `KSA_Cat.Anim.Run.glb`. The MMU has three joints and one retract Action. Including
the dance this gives 40 Actions. The studio opens with **MMU geometry** unchecked in
the Outliner to match both embedded dances. Check it to preview other Actions with the
pack and its labels, initially at the RCS-off end of the retract Action.
Both legacy runs and the MMU clip retain their original top-level
joint keys with those curves muted to match KSA's root handling.

The helmet ear mask uses four preview constraints. Mute them when editing ear motion.
Export automatically excludes this overlay. The solid viewport hides glass and eye shells
so the face remains visible. Cycles includes them, studio lighting and a floor at render time.
Press F12 for a single rendered frame. The supplied helmet and MMU sit on their original
sockets. Extreme arm poses can intersect the equipment, so check silhouettes in profile too.

## Neat

The Neat.blend library contains the approved Action, the NEAT camera collection, packed maps and flash. Append both the Action and the collection for edits in a clean local studio. Play frames 1 through 124 at 60 fps. Key 125 repeats the opening pose. The button reaches full travel and the light peaks on frame 68 (67/60 seconds from playback start).

From the repository root, regenerate the two rigid GLBs, texture maps, EVA1 and CAM1 tracks together with

```powershell
& $b -b artifacts/eva/KittenEva-Studio.blend --python-exit-code 1 -P tools/kitten-eva/neat.py
```

The exporter keeps the GLB vertices in Blender local axes and applies the inverse rig transform to the camera pose. The little-endian CAM1 header stores the magic, uint32 sample count, float32 duration, then three floats each for lamp offset and color. Each sample stores twelve floats for camera XYZ, quaternion XYZW, uniform scale, local button XYZ and light energy. Both mesh origins must stay fixed. Recheck clearance with the pack hidden and inspect the native game capture after editing.

## Moon Shot

Append the **Moon Shot** Action and **MOON** collection from the adjacent library to a clean studio. Preview frames 1–336 at 60 fps. Frame 337 closes the loop. The wedge and ball use one small swatch atlas. The ball drops from visor height at frame 70, touches down at 124, makes one small bounce and rests from 146. Impact and Release markers at 221 and 227 delimit the first 100 ms of travel. The exported velocity comes from the first two airborne intervals. Preview gravity is lunar, with the game substituting the local acceleration for flight. Keep the ball radius at 32 mm to match the native collider.

```powershell
& $b -b artifacts/eva/KittenEva-Studio.blend --python-exit-code 1 -P tools/kitten-eva/moon.py
```

GLF1 stores the sample count, duration, zero-based impact and release indices, then launch XYZ in model cm/s. Each sample packs club XYZ, quaternion XYZW and scale followed by ball XYZ and scale, all little-endian floats. The exporter writes both meshes, their maps and both tracks.

## Verification

```powershell
& $b -b artifacts/eva/KittenEva-Studio.blend --python-exit-code 1 -P tools/kitten-eva/verify.py -- artifacts/eva/prepared
& $b -b artifacts/eva/KittenEva-Studio.blend --python-exit-code 1 -P tools/kitten-eva/clearance.py
py -3.14 tools/kitten-eva/check.py $b
dotnet build mods/dance-party/DanceParty.slnx -c Release -m:1
dotnet run --project mods/dance-party/tests -c Release --no-build
```

The Blender verifier checks the saved project against the prepared skin hierarchy, weighted meshes,
per-channel key counts, Action slots and packed textures. It compares the upper arm and forearm
lengths to the rest skeleton at every frame. For each half phrase it also
checks both sides of the circle, the crest, opposite hip sway and same-side return. At the pull
the rear wrist must cross the centerline by at least 4 cm for three consecutive frames.
Inspect frames 28 and 66 from the back to see both passes.

`clearance.py` checks the active body Action in a full character project. It tests each frame
and half frame, including both endpoints (301 poses for Windmill Floss, 867 for You can't C me, 121 for Dab, 457 for Griddy, 249 for Neat, 305 for Running Man and 265 for Roger Rabbit). It groups skin triangles
by dominant bone weight and checks the posed gloves and sleeves against the suit, helmet shell and visor glass.
It includes the pack for custom Actions or when **MMU geometry** is checked. It excludes
shared seams and the upper arm's shoulder joint. This sampled check cannot rule out all
contacts between samples or during game transitions. Match the preview to the routine's
`DropPack` setting. Check the transition in KSA for routines that drop the pack.

The robot check uses the Pillow environment above. It compares the demo export to the embedded file,
separates the robot skin and animation, checks BC1 and BC7 decoding, reimports, saves, reopens
and compares every joint sample. To update the demo, export the active EVA Action from the kitten project to
`mods/dance-party/lib/Windmill Floss.eva` before rebuilding.
The [game scenario](../../mods/dance-party/docs/game-tests.md) exercises playback.

## EVA1 layout

Little-endian header with four ASCII bytes `EVA1`, two uint32 counts (tracks, samples per track)
and float32 duration in seconds. Each track begins with bone and parent names, each prefixed by
its UTF-8 byte count in one byte. Each uniformly spaced sample stores ten float32 values in
parent-local TRS order (translation XYZ, quaternion XYZW, scale XYZ). The exporter evaluates the
pose including constraints, keeps quaternion signs continuous and omits rest-only tracks.
The player binds names against the live skeleton and starts omitted joints at the default pose. KSA animates the unkeyed facial joints.
The custom format requires Dance Party. It does not modify Core assets or register global locomotion states.
