# Dance Party

Install the `dance-party` folder from the ZIP in your StarMap mods directory. Dance Party runs independently of Unscience. The mod includes Windmill Floss and You can't C me. Music comes from your own files.

## Play

Take control of an EVA kitten and press **Shift+E**. On a fresh wheel, button 1 plays **Windmill Floss** (5 seconds), button 2 opens **Music**, and button 3 plays **You can't C me** (7.224 seconds). Selecting a dance closes the wheel. Dances loop by default. Both dances hide the equipped pack so it clears the kitten's arms.

Your saved wheel stays as you arranged it. To add the new gesture, select an empty button and choose **Dance** → **You can't C me**.

- Walk or use manual RCS to stop a dance and its paired audio. Drifting is fine.
- Choose an audio-only button to start a track without interrupting your dance. An independent track can keep playing while you walk. A new track replaces the previous one.
- **Escape** stops both, including delayed playback. Changing kittens also stops playback.
- Click a folder to enter it. Click the center or right-click to go back. At the main wheel, the center opens settings and a right-click dismisses the wheel. Shift+E toggles the wheel without stopping playback.

## Set up music

1. Open **Mods > Dance Party > Audio library**. Choose **Import audio...** to copy a file, or **Open folder** to drop several files into the library and **Rescan**. Use WAV, MP3, Ogg Vorbis or FLAC. The picker keeps the source file and avoids overwriting names.
2. Select a file, preview it, and optionally enter a label. Clear the label to show the filename including its extension. Labels apply across wheels.
3. To create a song menu, open **Wheel**, select **Music**, then **Edit folder**. Switch to **Audio library** and choose **Fill empty buttons**. It uses files in filename order and keeps assigned buttons.

## Customize a button

Click an empty wedge to edit it directly, or choose **Mods > Dance Party > Wheel**. Each wheel holds 1–12 buttons numbered clockwise from the top. Shrinking a wheel hides extra assignments until you expand it again. Move buttons up or down to reorder them.

- **Dance** selects a built-in animation. Uncheck **Loop** to play it once. Each button remembers its own choice, so you can put the same dance on two buttons with different settings. Enable **Play audio** to pair a track with the dance. The track has its own repeat controls and stops when the dance ends.
- **Audio** plays a file on its own.
- **Folder** opens another wheel with its own size and choices. The default Music folder holds eight buttons.
- **Empty** clears the action. The button remembers its previous settings if you switch back.

| Audio control | Behavior |
|---|---|
| Volume | 0–200%, default 100%. Uses KSA's music mixer. |
| Speed | 0–200%, default 100%. Speed changes pitch. Zero pauses the track. |
| Initial delay | 0–5 seconds before the first play, default 0. |
| No repeat | Play once. This is the default. |
| Repeat N | Play once plus 0–10 extra plays. |
| Loop | Repeat until stopped. |
| Repeat delay | 0–5 seconds between plays, default 0. Available for Repeat N and Loop. |

Settings save automatically in `dance-party/settings.json` under the active KSA user data directory. The library lives beside it in `dance-party/audio/`. Files must be directly inside that folder. In-game folders organize buttons independently of disk folders.

Animation choices are built in. Mod authors can [export new Actions from Blender](../../tools/kitten-eva/README.md) and register them in the mod before building.
