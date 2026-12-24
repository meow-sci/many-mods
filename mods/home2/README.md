# HOME2

An O'Neill cylinder in orbit: a drum 448 m across and 700 m long that turns twice a minute, so that its inside wall is a
floor with 1 g. Kittens walk on it, craft stand on it, and time warp still works with all of them in there. Mod id `home2`;
releases are tagged `home2-1.N.0`. Requires StarMap 0.5 or later.

## Use

1. Open **Mods > HOME2** in flight and press **Launch a drum**. It appears in orbit, already turning, and you have control
   of it. The **Drum** tab has the choices: which body, how high, how fast.
2. On the **Inside** tab pick **What** and **Where** and press **Spawn**, or **Spawn and control** to be the kitten or craft you
   just made. There are places on the floor, halfway up, on the axis, by the spokes and in and outside the open end.
3. Walk. The camera's up is the drum's up when you stand on the floor, and it stays on
   the inside of the floor as it stays above the ground on a planet.

One end is open, so ships can fly in and out. The other end has six spokes and a hub with a docking port on
both faces, outside and inside.

**Counterweights** keep the drum turning about its own axis when something heavy is attached to one side. Ten steel weights slide on
rods inside the drum: two rods cross at the hub end, four stand at the open end, and four run along the floor in low tubes that you can
walk and drive over. Windows and a row of lights show where each weight is. They need time: half a metre a second. The
**Balance** tab shows what they do, and has a load to try them with. They count what is docked, not what lies on the floor.

**Set of balls beside the kitten** puts down eight balls from foam to tungsten, and **Pop up** throws things off the floor to
a height you choose, to watch where they land. They come down ahead of where they left: in the air
they fly straight on, and that is a shorter way than the floor's round one. The balls survived every fall. A kitten can die
from 15 m, and craft break from much less; the window warns you
([known issues](docs/known-issues.md#landings-are-hard)).

The **Warp** tab shows the time warp asked for, the warp reached, and what holds it back.

## Good to know

- Only what touches the drum feels gravity. Something let go **Halfway to the floor** drifts out and meets the
  floor after 8 seconds at about 40 m/s, which breaks a craft. Choose **Floating** to have it stay there.
- What lies still on the floor for a second is *parked*: it rides with the drum and costs next to nothing, at any time
  warp. It wakes when you use it, or when something moves towards it.
- Loose things inside are followed step by step while they are close to a wall, and that does limit time warp.
- The drum weighs 1.5 million tonnes. Its counterweights, 7,000 tonnes in all, can balance about 1,700 tonnes on the floor at
  mid length, and 850 near an end. With more than that on one side the drum turns a little beside its axis, and the Balance tab says so.
- Docking is the game's own: no help from the mod. The ports are on the axis, and the drum turns.
- A docked ship that holds its attitude fires against the turning drum the whole time, and the drum cannot warp meanwhile. Switch
  the hold off.
- Games saved with the 280 m drum of the first versions load with this one in its place.
- 24 things in one drum is the most the window will make.
- There is no air inside. Kittens keep their helmets on, and their supplies run out like anywhere else.
- The Scout, Surveyor and Moon Buggy in the list need the mod Out of Alignment Rovers and an up-to-date Out of Options rover core
  (`ooo-rovers-core`, newer than 1.48.0). With an older core they lie on their bodies and do not drive. On the
  floor they are heavier with the spin and lighter against it.
- A saved game with a drum in it needs the mod to load.

Developer docs: [docs/index.md](docs/index.md).
