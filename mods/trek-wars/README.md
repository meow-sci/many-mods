# Trek Wars

The original U.S.S. Enterprise NCC-1701 for Kitten Space Agency. The mod includes nine modular sections, a prebuilt vehicle and red-orange nacelle collectors that stay lit in eclipse. The prebuilt includes seven VTOL jets, a concealed forward drive, a radio and six-axis RCS.

Open **art/Enterprise.blend** for the assembled ship. The Rendering workspace holds the saved KSA-style views. Layout shows the model, and F12 uses a separate studio rig. The game lighting approximation is reproduced with the repository showcase.

![KSA lighting review](docs/media/Beam.png)

## Load the Enterprise

Install the `trek-wars` folder from the Release ZIP in your instance’s `mods` directory and enable it in StarMap 0.5.4. Start KSA and choose **Launch Existing Vehicle → USS_Enterprise_NCC_1701**. Trek Wars installs the [bundled design](assets/Vehicles/Enterprise) on startup.

Trek Wars keeps `Vehicles/Enterprise/vehicle.xml` and `meta.toml` in sync with the bundled design. **Save custom designs under a different name in a separate folder.** The next startup replaces edits to those two files. Updating the template leaves ships already in flight and game saves alone. Removing Trek Wars leaves the template in place, but the ship still needs the mod’s parts to load.

## Fly from Earth

See the [flight guide](docs/flight.md) for launch, orbital insertion and switching back to lift. Stage 1 powers the seven VTOL jets. **Shut down and uncheck Active on the underside sensor dome before staging again.** Stage 2 enables the hidden forward drive. Select **Control From Here** at the bridge, then track **Ahead** with **Roll Up**.

## Build from Blender

The nine part assemblies link to [Library.blend](art/Library.blend). From the repository root, run `python mods/trek-wars/art/build_enterprise.py` to rebuild the native assets, vehicle save and installable mod. See [setup and verification](docs/overview.md#build-from-blender) for dependencies and options.
