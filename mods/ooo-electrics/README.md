# Out of Power Systems (OOPS)

Thirteen LED parts for Kitten Space Agency. Mark a rover's corners, light the ground beside a hatch or aim a
pair of headlights down the trail. The parts work on any vehicle with a suitable mounting surface.

## Install

Copy the `ooo-electrics` folder from the ZIP into `Documents/My Games/Kitten Space Agency/mods/`.
Start KSA and choose **Enable** when it finds the mod. The base game loads the parts directly.
StarMap, [Out of Options Rovers (Core)](../ooo-rovers-core/README.md) and [Out of Alignment Rovers](../ooo-rovers/README.md) and [ooo-launch-complex](../ooo-launch-complex/README.md) are optional companions.
The part IDs used in vehicle designs are documented in the [parts reference](docs/parts.md).

## Choose a light

In the vehicle editor, open **Lights** and look for **Rover LED**. These are the widths across the
mounts and the power draw per part when lit.

| Part | Width | Power | Use |
| --- | ---: | ---: | --- |
| Button, amber (orange), red, green, blue or warm white | 108 mm | 0.6 W | A single round marker for a tight corner |
| Marker, amber (orange) or red | 500 mm | 2 W | A thin strip to outline the sides or rear |
| Warm white strip | 120 mm | 2 W | A little light beside a step or hatch |
| Warm white strip | 400 mm | 6 W | A wider wash of light along a sill |
| Short flood bar | 246 mm | 10 W | Four cells for a narrow mounting spot |
| Flood bar | 446 mm | 20 W | Eight cells for a wide work area |
| Twin headlight bar | 284 mm | 14 W | Two beams aimed slightly apart |
| Spotlight | 116 mm | 7 W | One focused beam |

Mount buttons and strips by their flat backs. The flood bars, headlights and spotlight stand on a pair
of independent bracket feet. Give the vehicle a power supply and use **Light Switch** in the part controls.
The markers glow with a short-range colored light around the lens. All white projected beams use warm 2700 K light.

On a lamp with a tilting head, use **Actuate** to aim the beam. With a level base, the low end points
10° down, and the slider travels a full 360° around the hinge back to that starting angle.

Before uninstalling, remove the lights from any designs you want to keep using. KSA needs the part
definitions to load them.

[Developer documentation](docs/index.md)
