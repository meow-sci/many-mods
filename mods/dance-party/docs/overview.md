---
type: Mod Overview
description: How the EVA wheel plays a Blender clip once or on a loop for one kitten.
---

# Runtime

The wheel handles selection before drawing each frame. Starting or switching a dance dismisses the overlay immediately. A failed selection keeps it open so the player can read the error and try another clip.

`src/Mod.cs` consumes Shift+E on a controlled EVA and Escape during menu or dance ownership. It tracks releases to avoid also dispatching stock controls. The foreground ring in `src/Wheel.cs` follows Stargato's AdjustHud geometry. Each slot shares its angular inset with hit testing. The overlay reserves its footprint and suppresses mouse presses that would also pick parts or move the camera.

`lib/Routine.cs` explicitly lists the built-in Actions available in settings. The library embeds `lib/*.eva` by filename. `lib/BlenderClip.cs` validates a selected stream against the current skeleton before swapping players. All four built-in routines suppress the dancing kitten's MMU draw. A new wheel puts Windmill Floss, Music, You can't C me, Dab and Griddy on buttons 1–5. Loading a saved wheel preserves the player's layout.

`lib/Dance.cs` resets the kitten to its rest pose before KSA runs its facial processors. KSA expressions also write the head joint. A second processor applies only keyed Blender tracks after expressions, preserving the authored head tilt and the native facial motion. KSA still advances locomotion. The player divides out gait speed. Each dance reads its button's `Loop` flag at startup. New buttons and saved assignments without the flag default to true. Looping playback wraps at the clip duration. Single playback holds the last sample until the next frame check detaches both processors, restores pack visibility and stops paired audio before processing any scheduled repeats. No clock, selection or menu state is saved. Movement checks run even with the UI hidden.

# Wheels and local audio

The Mods entry and main wheel center open `src/SettingsWindow.cs`. The editor uses shared ConsoleUi and the same MediaLibrary browser as Influenced. `ModDataDirectory.Open` uses KSA's active instance to create `.mods/dance-party/`. The settings file and the audio library share this root. `src/Party.cs` scans the audio folder on startup, opening settings, import and Rescan. File labels are global. Each button stores its own audio options, including dance buttons with optional playback. Folders have their own button list and visible count. The editor allows ten nested levels. Shrinking or changing a button type keeps its inactive values. JSON writes are debounced and flushed on close and shutdown.

`lib/AudioTrack.cs` owns a single 2D FMOD stream on the music channel. Selection starts the initial timer while opening the file. A channel starts paused so the volume and speed apply before the first sample. Speed zero keeps it paused. Completion starts the repeat wait and checks the extra play count. These timers use real time. A paired track ends with its dance. Independent audio continues until playback ends, another file replaces it, control changes or Escape is pressed. Preview stops when the editor closes. Playback and pending timers are transient.

# Checks

From the repository root run

```powershell
dotnet build mods/dance-party/DanceParty.slnx -c Release -m:1
dotnet run --project mods/dance-party/tests -c Release --no-build
py -3.14 tools/release/validate-stage.py artifacts/stage/dance-party --mod-id dance-party --project mods/dance-party/DanceParty.csproj
```

Run the [game scenario](game-tests.md) for live input, native sampling and cancellation. The [Blender round trip](../../../tools/kitten-eva/README.md#verification) compares the embedded bytes with a fresh export.
