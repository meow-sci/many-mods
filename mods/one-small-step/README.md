# One Small Step

Look back after an EVA. Every moving kitten leaves a trail of ribbed overshoe impressions in the terrain. The newest tread softens older ones where they cross. Ten textures range from deep soles with raised edges to a few faint heel ribs.

![Bootprint on Luna](docs/media/screen2.webp)

Extract the `one-small-step` folder from the release zip into your KSA instance's mods folder and enable it in StarMap. No rover mod is required.

## Mods > One Small Step

- **In memory** controls how many prints stay in the current world across all kittens and bodies. The default is 2,048. Choose up to 8,192 or set zero to clear the trail and disable new prints.
- **Per save** keeps the newest prints up to this limit, also 2,048 by default. Set zero for session-only prints. Saving with zero replaces any previously saved trail in that slot.
- **Full or deep** sets the probability for new steps. At the default of 70%, the other steps split into 20% partial and 10% light. The exact same texture never appears twice in succession.
- Choose **Apply** to save the settings. Lowering the memory limit drops older marks immediately. **Defaults** resets the sliders. Choose **Apply** to confirm.

The mod writes `one-small-step.bin.gz` beside the game save. Copy it along with that save. The marks are a visual surface effect. They do not change terrain height or traction. Prints are drawn within 96 metres and reappear when you return.

[Implementation and verification](docs/index.md)
