# Trek Wars

The original U.S.S. Enterprise NCC-1701 for Kitten Space Agency. The mod includes nine modular sections, a prebuilt vehicle and red-orange nacelle collectors that stay lit in eclipse. The prebuilt includes seven VTOL jets, a concealed forward drive, a radio and six-axis RCS.

Open **art/Enterprise.blend** for the assembled ship. The Rendering workspace holds the saved KSA-style views. Layout shows the model, and F12 uses a separate studio rig. The game lighting approximation is reproduced with the repository showcase.

![KSA lighting review](docs/media/Beam.png)

## Load the Enterprise

Install the `trek-wars` folder from the Release ZIP in your instance’s `mods` directory and enable it in StarMap 0.5.4. Start KSA and choose **Launch Existing Vehicle → USS_Enterprise_NCC_1701**. Trek Wars installs the [bundled design](assets/Vehicles/Enterprise) on startup.

Trek Wars keeps `Vehicles/Enterprise/vehicle.xml` and `meta.toml` in sync with the bundled design. **Save custom designs under a different name in a separate folder.** The next startup replaces edits to those two files. Updating the template leaves ships already in flight and game saves alone. Removing Trek Wars leaves the template in place, but the ship still needs the mod’s parts to load.

## Crew

In **Launch Existing Vehicle**, select **Fill ALL vehicle seats** or assign up to four kittens individually. The saucer has two rows of seats and supplies for about three days with four crew. You can also fly by radio with the seats empty. The interior has no modeled IVA cockpit.

## Fly from Earth

At GSC ELA-4, right-click the top bridge dome and choose **Control From Here** once before liftoff. Set **Ahead** and **Roll Up** for level VTOL. **Up** would aim the bow at the sky. Leave the bridge selected when changing engines. Shut down and disable VTOL before activating the nacelle drive. See the [flight guide](docs/flight.md) for cutoff, orbit and landing.

## Build from Blender

The nine part assemblies link to [Library.blend](art/Library.blend). From the repository root, run `python mods/trek-wars/art/build_enterprise.py` to rebuild the native assets, vehicle save and installable mod. See [setup and verification](docs/overview.md#build-from-blender) for dependencies and options.
