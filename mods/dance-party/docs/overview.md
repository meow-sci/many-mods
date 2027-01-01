---
type: Mod Overview
description: How the EVA wheel plays a Blender clip a chosen number of times or continuously for each EVA kitten.
---

# Runtime

Dances and gameplay tracks are keyed by the originating KittenEva object. Only the open wheel and player commands follow control. Escape targets the controlled kitten. Movement and disposal checks run on each owner. Shutdown disposes all processors, camera meshes and channels. Removing a dance leaves any independent audio alone.

The wheel handles selection before drawing each frame. With the HUD visible, StarMapAfterGui draws the overlay. F2 skips that callback, so the existing OnFrameViewports prefix draws it after PrepareImGui when DrawUI is false. The mod never changes the HUD flag. The hub and empty slots can open settings over the hidden HUD. F2 still hides a settings window opened with the HUD visible. Starting or switching a dance dismisses the overlay immediately. A failed selection keeps it open so the player can read the error and try another clip.

`src/Mod.cs` consumes Shift+E on a controlled EVA and Escape during menu or dance ownership. It tracks releases to avoid also dispatching stock controls. The [shared radial menu](../../../shared/RadialMenu/README.md) owns the foreground ring, pointer input and navigation. `src/Wheel.cs` maps assignments to visible pages, icons and captions. `src/Mod.cs` handles the root hub, empty slots, playback and dismissal. Each slot shares its angular inset with hit testing. The wheel draws its audio hints last on the foreground list so the wedges cannot cover them. The hub and wedges share the same translucent grayscale palette. The overlay reserves its footprint and suppresses mouse presses that would also pick parts or move the camera.

`lib/Routine.cs` explicitly lists the built-in Actions available in settings. The library embeds `lib/*.eva` by filename. `lib/BlenderClip.cs` validates a selected stream against the current skeleton before swapping players. A new wheel puts Windmill Floss, Music, You can't C me, Dab, Griddy, Neat, Moon Shot, Moonwalk, Running Man and Roger Rabbit on buttons 1–10. Loading a saved wheel preserves the player's layout.

`lib/Dance.cs` resets the kitten to its rest pose before KSA runs its facial processors. KSA expressions also write the head joint. A second processor applies only keyed Blender tracks after expressions, preserving the authored head tilt and the native facial motion. KSA still advances locomotion. The update before light submission advances every active clock once per rendered frame using simulation time. This keeps distant kittens on time even when KSA skips pose updates. Each dance reads its button's `Loop` and `PlayCount` at startup. With Loop off, Dance plays sets the total number of passes (1–10). Moonwalk defaults to four 2.4-second passes with Loop off. Other dances default to continuous playback and one pass when Loop is turned off. Switching from Moonwalk to another dance restores the looping default. Saved wheels retain their Loop flags. Missing play counts use the dance default. Playback wraps at the clip duration. The last pass holds its final sample until the next frame check detaches both processors, starts the pack return and stops paired audio before processing any scheduled repeats. No clock, selection or menu state is saved. Movement checks run even with the UI hidden.

## Backpack

Each kitten has an independent PackMotion that outlives its dance during the 200 ms return. Capture the MMU chest socket when starting. Apply the animated transform immediately before the original AnimatedRenderable.Draw, after KSA updates the MMU arm and attachment. The pose is evaluated in EVA model centimetres and multiplied by the current viewport's body transform. The rest socket comes from the default local hierarchy so dancing torso motion cannot tug on the grounded pack.

Moonwalk keeps the MMU attached. `src/Moonwalk.cs` registers each dancer by reference for the ground physics worker. It wakes a grounded kitten and requests backward velocity along the projection of the kitten's nose onto the local horizontal plane. KSA still controls traction, facing and collisions. `lib/GlideSpeed.cs` corrects for friction using measured ground speed, targeting 59.2 cm per 2.4-second loop with a bounded correction. The dance plays in place without propulsion outside grounded mode. Manual translation takes priority and stopping removes the request.

For the other dances the pack clears the arms, drops to the boot plane at 320 ms and rocks once until 540 ms. The emote starts on the same frame. The drop runs only once across loops and direct switches. Return blends to the live socket with a slight lift. This visual effect has no physics, collision, terrain sampling or inventory state. The equipment and RCS remain functional.

## Moon Shot

The GLF1 track uses the same phase as the EVA clip. The club and striped ball are independent rigid meshes. The drop and one bounce are authored to boot height. At impact sample 220 the ball starts a short analytic arc using the exported velocity and local gravity. At sample 226 or the first subsequent physics boundary, transfer the last displayed position, spin and instantaneous velocity to native debris. The first available solver boundary after a frame hitch can be late. Skip stale launches more than 0.5 s after impact and launches outside a local physics bubble.

The postfix on Universe.ApplyClothSolvers runs after physics results and before vehicle enumeration and the next dispatch. SpawnSubPartDebris copies a temporary part template into the owner's bubble, including motion and the angular lever arm. Add the stroke in body coordinates, update the flight plan and let KSA simulate the result. Native cleanup can remove the ball. The live cap and 60 s retirement timer apply only to objects tracked in this session. Reloaded debris follows the game's cleanup policy.

## Neat camera

The Neat Action and the embedded CAM1 track use the same phase. The camera is authored relative to the EVA model, so the left hand can approach independently. The shutter and flash move with the camera. The existing AnimatedRenderable.Draw hook submits two static meshes only for the dancing model and its current view. Both meshes share the PBR material in Assets/Neat.xml. A zero scale skips drawing during stow. KSA uploads lights before drawing kittens. The Program.UpdateRenderingResources prefix also samples each Neat camera and submits its transient point light. The pose callback reads this phase without advancing it again. Disposing the dance unregisters both mesh handles. The prop adds no physics, inventory, screenshot or audio behavior.

# Wheels and local audio

The Mods entry and main wheel center open `src/SettingsWindow.cs`. The editor uses shared ConsoleUi and the same MediaLibrary browser as Influenced. `ModDataDirectory.Open` uses KSA's active instance to create `.mods/dance-party/`. The settings file and the audio library share this root. `src/Party.cs` scans the audio folder on startup, opening settings, import and Rescan. File labels are global. Each assignment can override its wheel caption with two lines. The renderer measures the longer line to set a shared font size and centers each line under the icon. The default breaks in Windmill Floss and You can’t C me apply to existing wheels too. A two-line caption takes priority over the paired audio subtitle, with the track still available on hover. Each button stores its own audio options, including dance buttons with optional playback. Folders have their own button list and visible count. The editor allows ten nested levels. Shrinking or changing a button type keeps its inactive values. JSON writes are debounced and flushed on close and shutdown.

Each gameplay `lib/AudioTrack.cs` owns a 3D FMOD stream on the music bus and snapshots its options. Each repeat starts a paused channel with squared linear rolloff from 3 to 60 metres. The channel receives the original kitten's listener-relative KSA SpatialAudio position and velocity each frame. Doppler is disabled to preserve timing. A separate 2D preview uses the live editor values. Selection starts the initial timer while opening the file. A channel starts paused so the volume and speed apply before the first sample. Speed zero keeps it paused. Completion starts the repeat wait and checks the extra play count. These timers use real time. When a dance ends or a wheel track is stopped or replaced, detach it immediately and fade audible playback to zero over 150 ms on FMOD's parent DSP clock. Stop the channel at the final point. Release it when playback ends, with a 500 ms real-time fallback for a stalled mixer. Drop pending waits and paused sounds immediately. Independent audio continues until playback ends, another file replaces it on that kitten, its owner disappears or Escape is pressed while controlling it. Preview stops when the editor closes. Playback and pending timers are transient.

# Bundled audio

`Assets/DefaultAudio.zip` contains the five original Ogg Vorbis files at the archive root. Keep loose OGG files out of Git. Replace the archive when changing recordings. The Release target `ExpandDanceAudio` unpacks into a clean intermediate folder and passes the files to the normal distribution target as `Audio/*.ogg`. The stage and release ZIP contain the playable files. No runtime extraction or conversion is needed.

`Routine.BuiltIns` supplies the default wheel order and audio keys. The Music folder occupies slot two. `PartySettings` pairs five dances on a fresh wheel and leaves Dab, Moonwalk, Running Man and Roger Rabbit silent. Loading a saved wheel preserves existing choices. The Neat repeat delay covers the difference between 124/60 seconds of animation and 76,347 samples at 48 kHz. Playback still uses the real-time FMOD clock so simulation speed and pauses can affect alignment.

`Party` resolves only the declared bundled keys relative to the loaded mod assembly. Imported files keep their original flat filename keys and use the instance library. A local `neat.ogg` and the bundled `Audio/neat.ogg` have independent labels and selections. Both use the same preview and spatial playback paths.

# Checks

From the repository root run

```powershell
dotnet build mods/dance-party/DanceParty.slnx -c Release -m:1
dotnet run --project mods/dance-party/tests -c Release --no-build -- mods/dance-party/Assets/DefaultAudio.zip artifacts/stage/dance-party
py -3.14 tools/release/validate-stage.py artifacts/stage/dance-party --mod-id dance-party --project mods/dance-party/DanceParty.csproj
```

Run the [game scenario](game-tests.md) for live input, native sampling and cancellation. The [Blender round trip](../../../tools/kitten-eva/README.md#verification) compares the embedded bytes with a fresh export.
