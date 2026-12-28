# Trek Wars

The original U.S.S. Enterprise NCC-1701 for Kitten Space Agency. This asset-only build includes nine modular sections, a prebuilt vehicle and red-orange nacelle collectors that stay lit in eclipse. Propulsion and flight systems are outside the current art build.

Open **art/Enterprise.blend** for the assembled ship. The Rendering workspace holds the saved KSA-style views. Layout shows the model, and F12 uses a separate studio rig. The game lighting approximation is reproduced with the repository showcase.

![KSA lighting review](docs/media/Beam.png)

## Load the Enterprise

Install the `trek-wars` folder from the Release ZIP in your instance’s `mods` directory and enable it. Copy the whole [Enterprise](assets/Vehicles/Enterprise) folder into that instance’s `Vehicles` directory. Keep [vehicle.xml](assets/Vehicles/Enterprise/vehicle.xml) and [meta.toml](assets/Vehicles/Enterprise/meta.toml) together. KSA skips a new save without its metadata. Back up an existing Enterprise save before replacing it.

## Build from Blender

The nine part assemblies link to [Library.blend](art/Library.blend). From the repository root, run `python mods/trek-wars/art/build_enterprise.py` to rebuild the native assets, vehicle save and installable mod. See [setup and verification](docs/overview.md#build-from-blender) for dependencies and options.
