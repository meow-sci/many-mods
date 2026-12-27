# Authoring EVA Actions in Blender

Open **Windmill Floss.blend** in Blender 5.3 and press Space. The file contains an original robot
with a 36-joint body rig for editing the dance. It has no game art. The Action animates 15 joints.
Frames 1–150 play at 30 fps, with a matching key at 151 for exactly five seconds between endpoints.
`motion.py` builds the choreography with opposing arm circles, waist sweeps and a two-link knee
solve that keeps the ankle targets planted.

## Export an Action

1. Save a copy of the project. Select **EVA**, then open Dope Sheet → Action Editor and duplicate
   the Action. Name the copy and enable Fake User. Turn on overlays with Shift+Alt+Z if hidden.
2. Pose and key the bones. Keep the rest pose, parent relationships and names intact. Key
   `Root_M` for hip movement. KSA owns the top-level `root` and vehicle motion. Set the Action
   range or use the first and last keys as endpoints. Only the selected Action is baked.
3. Run from the repository root. Substitute your file and Action names.

```powershell
$b = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
& $b -b 'tools/kitten-eva/Windmill Floss.blend' --python-exit-code 1 -P tools/kitten-eva/export.py -- 'My Dance.eva' --action 'Windmill Floss'
```

Omit `--action` to use the saved active Action. Put the resulting file in
`.unscience/animations/` under the active KSA user data folder. Start KSA with this branch's
Unscience build and select **F11 → Kitten Animations → Animations → Blender** on an EVA kitten.
The embedded Windmill Floss needs no file installation. Pick a unique filename for edits.
The catalog loads when a target first binds. Restart the game to pick up file changes.

## Build a character project from supplied assets

Use Python 3.14 with Pillow 13 for preparation and Blender 5.3 for the scene. Supply a Core-format
source folder containing `CharacterAssets.xml`, the referenced `Characters/` glTF, BIN and GLB
files, and `Textures/Characters/`. Keep local art and generated projects under ignored `artifacts/`.
Use a fresh output folder and a new blend filename for each import. These commands overwrite outputs.

```powershell
py -3.14 -m pip install --target artifacts/eva/python Pillow==13.0.0
$env:PYTHONPATH = (Resolve-Path artifacts/eva/python).Path
py -3.14 tools/kitten-eva/prepare.py artifacts/eva/source artifacts/eva/prepared
& $b -b --factory-startup --python-exit-code 1 -P tools/kitten-eva/studio.py -- artifacts/eva/prepared artifacts/eva/Character.blend
```

The default appearance uses the first texture set. Pass `--variant Siamese` or `--variant Tuxedo`
to preparation to change it. The importer remaps separate GLB tracks by node name before glTF
import, keeps original skin weights, packs textures and retains each imported Action with Fake User.
Select **EVA** to browse body Actions. The MMU arm has its own rig and Action. The exporter
targets body animation only. Helmet and visor are socket attachments. Blender previews PBR
materials, with approximate visor transparency. KSA's procedural fur, face processors, eye shaders
and locomotion blending are runtime effects.

On build 6121 expect 242 body joints, 36 XML-listed body clips, the additional
`KSA_Cat.Anim.Run.glb` take when present, three MMU joints and one MMU clip. Inspect socket alignment, material
slots, mesh deformation, and scrub the body and MMU Actions independently before authoring.
The full character pack has not been visually verified. The round-trip fixture below covers a
separate skinned robot and Action.

## Verification

```powershell
py -3.14 tools/kitten-eva/check.py $b
dotnet build mods/unscience/Unscience.slnx -c Release -m:1
dotnet run --project mods/unscience/kitten-animations.tests -c Release --no-build
```

The check uses the Pillow environment above. It compares the demo export to the embedded file,
separates the robot skin and animation, checks BC1 and BC7 decoding, reimports, saves, reopens
and compares every joint sample. To update the demo, export the master to
`mods/unscience/kitten-animations.lib/Windmill Floss.eva` before rebuilding.
The [game scenario](../../mods/unscience/docs/game-tests.md#blender-playback) exercises playback.

## EVA1 layout

Little-endian header with four ASCII bytes `EVA1`, two uint32 counts (tracks, samples per track)
and float32 duration in seconds. Each track begins with bone and parent names, each prefixed by
its UTF-8 byte count in one byte. Each uniformly spaced sample stores ten float32 values in
parent-local TRS order (translation XYZ, quaternion XYZW, scale XYZ). The exporter evaluates the
pose including constraints, keeps quaternion signs continuous and omits rest-only tracks.
The player binds names against the live skeleton and fills omitted tracks from its default pose.
The custom format requires Unscience. It does not modify Core assets or register global locomotion states.
