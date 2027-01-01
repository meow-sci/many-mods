# Dance Party

Install the `dance-party` folder from the ZIP in your StarMap mods directory. Dance Party runs independently of Unscience. Five dances come with audio. Dab, Moonwalk, Running Man and Roger Rabbit are silent by default. You can mute any dance or choose your own track.

## Play

Take control of an EVA kitten and press **Shift+E**. The wheel works with the HUD hidden by **F2**, and toggling the HUD keeps the wheel open. Selecting a dance closes the wheel. Cancelling a dance fades its playing audio out over 150 ms. Moonwalk plays four times by default. The other dances loop. Except during Moonwalk, the backpack slips off behind the kitten as the emote begins, settles with a little wobble, then slips back onto the shoulders in 200 ms when you stop. It stays down across loops and switches between dances that drop it.

| Button on a fresh wheel | Action | Duration | Bundled audio |
|---|---|---|---|
| 1 | Windmill Floss | 5 seconds | `windmill_floss.ogg` |
| 2 | Music folder | | |
| 3 | You can't C me | 7.224 seconds | `u_cant_c_me.ogg` |
| 4 | Dab | 2 seconds | Silent |
| 5 | Griddy | 3.8 seconds | `get_griddy.ogg` |
| 6 | Neat | 2.067 seconds | `neat.ogg` |
| 7 | Moon Shot | 5.6 seconds | `golf_ball_hit.ogg` |
| 8 | Moonwalk | 9.6 seconds (4 × 2.4) | Silent |
| 9 | Running Man | 2.533 seconds | Silent |
| 10 | Roger Rabbit | 2.2 seconds | Silent |

[Watch Moonwalk on Luna](docs/video/moonwalk-luna.mp4) (720p, 12.4 seconds, silent). The clip shows the default wheel, all four passes and the automatic stop.

**Moonwalk** keeps the backpack on and glides backward about 2.37 m over four passes on level ground. Enable **Loop** to keep going. In space the kitten dances in place without firing the jets.

**Running Man** alternates knee lifts with quick slides. **Roger Rabbit** crosses one boot in front, hooks it behind the other leg and hops to switch feet. Both loop in place until you stop them.

To add a dance to a saved wheel, open **Mods → Dance Party → Wheel** and assign it to a button.

Hover over a dance to see its track. The bundled pairings loop at 100% volume and speed with no initial delay. Longer tracks play across animation loops. Neat waits about 0.48 seconds between plays to match the camera motion.

Saved wheels keep their assignments. To add bundled audio to an existing button, open **Mods → Dance Party → Wheel**, select the button, enable **Play audio**, and choose a file marked **(built-in)**. Select **Loop** under **Repeat** for continuous playback.

**Moon Shot** drops a striped ball and chips it with a short wedge. For a matching 5.600 s sound, place the strike at 3⅔ s from the start (zero-based sample 176,000 of 268,800 at 48 kHz). Use 100% speed and zero start and repeat delays. After 0.1 seconds of animated flight it becomes physical debris and keeps travelling if you stop. For a single shot, turn off **Loop** and set **Dance plays** to 1. On an existing wheel assign Moon Shot in settings. Local physics is required for a live ball. Up to 16 shots can be active at once. Normal debris cleanup applies and the mod retires unpiloted balls after 60 simulation seconds during the session. A save taken during flight can contain debris.

**Neat** brings a camera up to the visor and snaps a photo with a brief flash. To pair your own shutter sound, put the click at 1.1167 seconds (sample 53,600 at 48 kHz). Use 100% speed and zero initial delay. For repeats at normal simulation speed, use a 2.0667-second file (99,200 samples at 48 kHz), Loop audio and zero repeat delay. Audio follows real time, so pauses and changes in simulation speed can shift the timing.

- Start a dance, switch vehicles and start another on a different kitten. Each keeps its own animation and audio settings. Changes to a button apply the next time you start it.
- Walk or use manual RCS to stop the controlled kitten's dance and its paired audio. Drifting is fine.
- Choose an audio-only button to start a track without interrupting your dance. An independent track can keep playing while you walk. A new track replaces only that kitten's previous track.
- **Escape** stops the controlled kitten's dance and audio, including delayed playback. Switch back to a kitten to stop it.
- Click a folder to enter it. Click the center or right-click to go back. At the main wheel, the center opens settings and a right-click dismisses the wheel. Shift+E toggles the wheel without stopping playback.

Wheel audio comes from the kitten that started it. Move the camera to hear the direction and distance change. Each source plays at full volume within 3 metres and fades to silence at 60 metres. It keeps playing out of earshot. Settings previews stay in 2D.

## Set up music

1. Open **Mods > Dance Party > Audio library**. Choose **Import audio...** to copy a file, or **Open folder** to drop several files into the library and **Rescan**. Use WAV, MP3, Ogg Vorbis or FLAC. The picker keeps the source file and avoids overwriting names.
2. Select a file, preview it, and optionally enter a label. Clear the label to show the filename including its extension. Labels apply across wheels.
3. To create a song menu, open **Wheel**, select **Music**, then **Edit folder**. Switch to **Audio library** and choose **Fill empty buttons**. It uses files in filename order and keeps assigned buttons.

## Customize a button

Click an empty wedge to edit it directly, or choose **Mods > Dance Party > Wheel**. Each wheel holds 1–12 buttons numbered clockwise from the top. Shrinking a wheel hides extra assignments until you expand it again. Move buttons up or down to reorder them.

Use **Label line 1** and **Label line 2** for a centered caption on any dance, audio or folder button. Clear both fields to restore its default. The label stays with that button. It leaves the dance name, folder name and audio library unchanged. When both lines are in use, hover over a paired dance to see its track.

- **Dance** selects a built-in animation. Uncheck **Loop** to set **Dance plays** from 1 to 10, including the first play. Each button remembers its own choice, so you can put the same dance on two buttons with different settings. Enable **Play audio** to pair a track with the dance. The track has its own repeat controls and stops when the dance ends.
- **Audio** plays a file on its own.
- **Folder** opens another wheel with its own size and choices. The default Music folder holds eight buttons.
- **Empty** clears the action. The button remembers its previous settings if you switch back.

| Audio control | Behavior |
|---|---|
| Volume | 0–200%, default 100%. Uses KSA's music mixer. |
| Speed | 0–200%, default 100%. Speed changes pitch. Zero pauses the track. |
| Initial delay | 0–5 seconds before the first play, default 0. |
| No repeat | Play once. This is the default for new audio assignments. |
| Repeat N | Play once plus 0–10 extra plays. |
| Loop | Repeat until stopped. |
| Repeat delay | 0–5 seconds between plays, default 0. Available for Repeat N and Loop. |

Settings save automatically in `<instance>/.mods/dance-party/settings.json`. The mod reads bundled tracks from its installed `Audio/` folder. Your imports live in `<instance>/.mods/dance-party/audio/`. Files must be directly inside that folder. In-game folders organize buttons independently of disk folders.

Animation choices are built in. Mod authors can [export new Actions from Blender](../../tools/kitten-eva/README.md) and register them in the mod before building.
