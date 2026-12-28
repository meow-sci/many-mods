# Dance Party

Dance Party is a standalone StarMap mod for Kitten Space Agency. Install the `dance-party` folder from the ZIP in your StarMap mods directory. If you used the Blender preview in Unscience, update Unscience and install Dance Party separately. No Unscience files are required.

1. Take control of an EVA kitten and stand still or drift.
2. Press **Shift+E** to open the wheel at the pointer. Click **Windmill Floss** at the top. The wheel closes as the dance starts.
3. The five-second dance repeats. Walk, use the kitten's RCS controls or press **Escape** to stop. Drifting without input keeps the loop going.

![Dance Party in KSA](docs/media/screen1.webp)

Press **Shift+E** again or right-click to dismiss the wheel without interrupting playback. **Escape** closes the wheel and stops playback together. Changing control also stops the dance. The jetpack stays equipped but disappears during Windmill Floss to make room for the rear arm sweeps.

## Add more dances

Export an Action with the [Blender tools](../../tools/kitten-eva/README.md). Save the `.eva` file in `dance-party/animations/` inside the active KSA user data folder. Move any custom clips from the preview's `.unscience/animations/` folder there. Give each one a short, distinct filename. Match the first and last poses and allow space for the pack.

Reopen the wheel to see changes. Each page holds six dances. Scroll for more pages. Empty slots are inactive.
