# Magic Legs

Landing legs that survive a soft touchdown in Kitten Space Agency, and still snap off when you slam into the ground.

The stock landing legs break at walking pace. Magic Legs makes the stock medium landing leg about five times stronger.
It works on every craft, including ones you have already built, saved or launched. There is nothing to set up, and
removing the mod puts the stock strength back.

Mod id `magic-legs`; releases are tagged `magic-legs-1.N.0`. It is game XML only, with no code, and
does not need StarMap.

## Install

Put the `magic-legs` folder from the ZIP in `Documents/My Games/Kitten Space Agency/mods/` and start the game. It asks
about the new mod once: choose **Enable**.

## How hard can I land?

Measured on the Moon with a four-legged lander, coming straight down:

| Lander | Legs hold | Legs start to break | Usually break |
| --- | --- | --- | --- |
| 5 t (nearly empty) | up to 8 m/s | around 12 m/s | not reached in the tests |
| 16 t (full tanks) | up to 4 m/s, nearly always at 5 m/s | 5 m/s | from 6 m/s |
| 31 t (very heavy) | not dependable even at 2 m/s | 2 m/s | 4 m/s |

Aim for 3 m/s or less, and slower if the craft is heavy. Weight matters as much as speed: the game loads the first foot
that touches with the whole craft's momentum. Uneven ground and luck matter too, so now and then a bad landing is
forgiven.

On stock legs, the 16 t lander lost legs at 2 m/s, and even after braking to about 1.5 m/s.

## Good to know

- Only the stock medium landing leg changes. Other parts break as before, and so does a craft that tips over onto them.
- Another mod that sets the same leg's `CrashTolerance` conflicts with this one: the mod later in the load order wins.

Developer documentation starts at [docs/index.md](docs/index.md).
