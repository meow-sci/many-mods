# HOME2

An O'Neill cylinder in orbit: a drum 448 m across and 700 m long that turns twice a minute, so that its inside wall is a
floor with 1 g. Kittens walk on it, craft stand on it, and time warp still works with all of them in there. Mod id `home2`;
releases are tagged `home2-1.N.0`. Requires StarMap 0.5 or later.

## Use

1. Open **Mods > HOME2** in flight and press **Launch a drum**. It appears in orbit, already turning, and you have control
   of it. The **Drum** tab has the choices: which body, how high, how fast.
2. On the **Inside** tab pick **What** and **Where** and press **Spawn**, or **Spawn and control** to be the kitten or craft you
   just made. There are places on the floor, halfway up, in an elevator and on the outside of both ends.
3. Walk. The camera's up is the drum's up when you stand on the floor, and it stays on
   the inside of the floor as it stays above the ground on a planet.

A spine runs along the axis from end to end, held by four square spokes at each end. Between the spokes the ends are open, so ships can fly in and out.

**Both ends are for docking**, end A and end B, with a large letter on each. In the middle of each hub stands a sled with a docking port. Dock to it, then open the **Docks** tab and pick the end: it has a button for
every place that sled can go to. The turntable turns, the sled takes your ship there, and the hub is free for the next one. Send an empty sled to the
hub the same way. A sled stops for what is in its way, and the tab says in red what that is. Sleds have their names painted on, such as 2B.

**A ship to practise with** is in the spawn list too: "Crew ship, docked to the hub" appears docked at the end you pick, if there is a sled with a free port.

**Elevators** run along both sides of each spoke between the floor and the hub, eight at each end, each with its name on the walls, such as 3B. Walk a kitten in and press **Hub** for that name in the **Elevators** tab: the floor carries it up,
and anything else you put in with it. Use the grab handles if you like your kittens where they are. Up there a ramp leads from the cabins to the hub's deck, and a ladder beside each elevator to the outside of its spoke. Outside, magnetic boots hold kittens to the hub and the spokes.

**The camera** can stay level with the floor or the deck, or turn with what you control: the **Inside** tab has the choice, and the game's camera key works too.

**The light bar** on the spine gives the drum its own day and night, 20 minutes long, whatever the sun outside does. The **Lights** tab sets how long a day is and
how much of the drum has it, and can make it dawn, noon, dusk or midnight where you are, or leave the light on or off for good. It also has the **searchlights** on the spine: tick a kitten or a craft and the nearest free one
follows it. **Disco** sends all the others wandering round the drum in changing colours. The lights along both sides of a road go on when something moves by, and half of them can serve as safety lights wherever it is dark.

**Counterweights** keep the drum turning about its own axis when something heavy is attached to one side. Twelve steel weights slide inside
the drum: eight on cables beside the spokes, and four along the floor in low tubes that you can
walk and drive over. The five lamps side by side on a tube that glow red show where its weight is. They need time: half a metre a second. They also take out
the wobble a heavy load leaves, so that the docking ports hold still. The
**Balance** tab shows what they do, and has a load to try them with. They count what is docked, not what lies on the floor.

**Point the axis** in the **Drum** tab to make docking easier: along the orbit's normal, as it is launched, or antinormal, or held as it is against the stars. The drum keeps spinning and turns
slowly, half an hour of game time for half a turn. The navball's attitude modes set the same thing, but the game wants a radio signal for those.

**Set of balls beside the kitten** puts down eight balls from foam to tungsten, and **Pop up** throws things off the floor to
a height you choose, to watch where they land. They come down ahead of where they left: in the air
they fly straight on, and that is a shorter way than the floor's round one. The balls survived every fall. A kitten can die
from 15 m, and craft break from much less; the window warns you
([known issues](docs/known-issues.md#landings-are-hard)).

The **Warp** tab shows the time warp asked for, the warp reached, and what holds it back.

## Good to know

- The drum is a part in the vehicle editor too. The editor's room, light and camera grow to hold it, or any other craft over 100 m.
- Only what touches the drum feels gravity. Something let go **Halfway to the floor** drifts out and meets the
  floor after 8 seconds at about 40 m/s, which breaks a craft. Choose **Floating** and it takes a quarter of an hour or
  more to drift down.
- What lies still on the floor for a second is *parked*: it rides with the drum and costs next to nothing, at any time
  warp. It wakes when you use it, or when something moves towards it.
- Loose things inside are followed step by step while they are close to a wall, and that does limit time warp.
- The drum weighs 1.5 million tonnes. Its counterweights, 42,800 tonnes in all, can balance about 7,700 tonnes on the floor at
  mid length, and 3,800 near an end. With more than that on one side the drum turns a little beside its axis, and the Balance tab says so.
- Docking is the game's own: no help from the mod. The ports are on the axis, and the drum turns.
- A docked ship does not hold an attitude of its own: in Auto the drum's axis follows the mode, slowly, and no thruster fires.
- The spin goes up to 7.5 rpm, 14 g at the floor. A red text in the window says when it is more than recommended: kittens fall over above 5 rpm, and in a
  low orbit what comes off the drum can be lost.
- Games saved with an earlier drum are not supported.
- 24 things in one drum is the most the window will make.
- There is no air inside. Kittens keep their helmets on, and their supplies run out like anywhere else.
- The Scout, Surveyor and Moon Buggy in the list need the mod Out of Alignment Rovers and an up-to-date Out of Options rover core
  (`ooo-rovers-core`, newer than 1.48.0). With an older core they lie on their bodies and do not drive. On the
  floor they are heavier with the spin and lighter against it.
- A saved game with a drum in it needs the mod to load.

Developer docs: [docs/index.md](docs/index.md).
