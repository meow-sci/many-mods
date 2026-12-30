# Save State Test

A small KSA experiment in per-part persistence. The **Save State Test Probe** inherits the small stock probe core. Its **Channel** dropdown accepts 0 through 9 and defaults to 0. It has no effect on radio communication.

## Try it

1. With StarMap installed, extract the release into your instance's mods folder so the manifest is at `mods/save-state-test/mod.toml`. Enable `save-state-test` after Core and restart KSA.
2. Place two **Save State Test Probe** parts in the vehicle editor. Scroll to the bottom of each part's details and choose different channels.
3. Save the design and reopen it in an empty editor. Launch and right-click either probe to change its channel. Open Details shows the same control.
4. Save the game, change the channels again and load that save. Each probe should show its saved number.

Keep the mod enabled for designs and saves using its part. Use a test save while experimenting. Tested with KSA 2026.12.16.6121 and StarMap 0.5.4.

![Channel choices in the flight menu](docs/media/screen1.webp)

## What this proves

KSA's own serializers write the module next to stock components in both `vehicle.xml` and `universe.xml`. No sidecar, custom serializer or save/load patch is involved. Harmony handles type registration, part construction and menu placement. See [how it works](docs/overview.md) and [verification](docs/game-tests.md).

Build from the many-mods root with `dotnet build mods/save-state-test/SaveStateTest.slnx -c Release` against the pinned game snapshot.
