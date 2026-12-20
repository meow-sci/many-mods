# Out of Power Systems (OOPS)

Fifteen LED parts for Kitten Space Agency. Mark a rover's corners, light the ground beside a hatch or aim a
modular headlight bar down the trail. The parts work on any vehicle with a suitable mounting surface.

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
| Marker strip, amber (orange), red, green, blue or warm white | 250 mm | 1 W | Five LED dies for marking sides, rear or access points |
| Spotlight | 125 mm | 7 W | One focused beam |
| Twin headlight bar | 250 mm | 14 W | Two beams aimed slightly apart |
| Quad headlight bar | 500 mm | 28 W | Four beams for a wider trail |
| Six-head headlight bar | 750 mm | 42 W | Six beams across a wide bumper |
| Eight-head headlight bar | 1,000 mm | 56 W | Eight beams across a full metre |

Mount buttons and strips by their flat backs. The five aimable lamps share the same projector, rear cooling cassette and 125 mm module pitch. They stand on a pair
of independent bracket feet. Give the vehicle a power supply and use **Light Switch** in the part controls.
The markers glow with a short-range colored light around the lens. All white projected beams use warm 2700 K light.

On a lamp with a tilting head, use **Actuate** to aim the beam. With a level base, the low end points
10° down, and the slider travels a full 360° around the hinge back to that starting angle.

The former short and full flood bars now have four and six projector heads. Their part IDs remain valid in existing designs. Check mounting clearance after upgrading because their widths have increased.

The amber and red strips now use the 250 mm housing. The old 120 mm white strip ID now selects the 250 mm warm-white marker strip. The former 400 mm white strip has been removed. Replace it in saved designs before updating.

Before uninstalling, remove the lights from any designs you want to keep using. KSA needs the part
definitions to load them.

[Developer documentation](docs/index.md)
