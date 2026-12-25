---
type: Known Issues
title: Known issues
description: Faults and gaps left open, how to see each, what was tried and the next step.
tags: [known-issues, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

# Things sit two centimetres aside after loading

* **See it**: `save-load`. A kitten and a probe core parked on the floor are 2.3 and 2.2 cm from their places after saving and loading.
* **Why**: the game saves attitudes to 0.0001 rad, which turns the drum by 2 cm at the floor under what lies in it.
* **Next**: nothing planned. Saving each parked body's place in the drum would mend it.

# A resting body creeps with parking off

* **See it**: `warp-matrix`, the log line "crept". Under the game's own physics a probe core crept 0.45 to 0.54 m along the floor in the course of
  the warp measurements.
* **Why**: not looked into. Parked bodies do not (below 0.01 mm), so it only shows with **Park things at rest** off.

# The camera on the floor

* **What it looks at slides out of the picture**: push the camera far under the floor, or zoom out more than about 270 m round the drum. The game lifts the
  camera out of the ground without turning it, on terrain too: 34 degrees off the middle at 40 m and 30 degrees under a kitten, 20 for a Gemini on the launch
  pad at 60 m. Left as the game has it.
* **Near an end it can still look through the lip from outside**: past the end there is no ground, so a camera low and far behind something near an end
  leaves the drum, drops to where it was asked to be and sees the outside of the lip or the shell (the picture `capsule-from-outside`). Terrain has no walls or edges, so the game has no rule for it.
* **It goes through** the hub, spokes, columns and their feet ([what is ignored](physics.md#the-camera-and-the-floor)), and the free camera goes through everything.
* **Not tested**: a second viewport. Each view's camera is asked for by itself.

# Rovers on the floor

Scout, Surveyor and Moon Buggy stand on their wheels, drive, turn, brake, park and land from a push (`rover-*` in
[game tests](game-tests.md)). It takes a newer [ooo-rovers-core](../../ooo-rovers-core/docs/rovers/integration.md#floors-in-orbit)
than 1.48.0; with an older one they lie on their bodies and do not drive.

* The game does not count a rover's wheels in its size. `wheelsBelow` in `assets/home2-spawn.json` is how far they hang down; a rover
  added to the list without it starts with its wheels in the floor and is thrown up.
* What else is open is [R24](../../ooo-rovers-core/docs/rovers/known-issues.md#r24-limits-of-driving-on-a-floor-in-orbit).

# Landings are hard

* **See it**: `pop-up-limits`, `rover-pop`. A Scout broke from 3 m, probe cores break from 4 m on, capsules from 7 m and kittens die from 15 m, not every
  time; see [the table](physics.md#pop-up).
* **Why**: the game's own limit on g. The floor stops a body in a step or two, and only the mod's balls are kept whole.
* **Done**: the window warns when the height picked can break what would go up.
  For kittens that is from 14.4 m/s, the fastest landing none of them died of; most still live from twice that height.

# A docked ship without a crew does not push without signal

* **See it**: dock an uncrewed ship to the drum where no station reaches it and hold a thruster key: it fires for one update.
* **Why**: the game's own rule since 2026.12.16.6121, for every craft with no able crew. With a crew on board, or with Require Signal off, it pushes
  as before. By the game's code its own Undock button is refused the same way, and the HOME2 window has none (`home2.undock` is for tests):
  such a ship stays docked until there is signal, a crew on board, or the rule is off. The button was not tried in the game.

# Attitude hold on a docked ship holds back time warp

* **See it**: `docked-thrusters`. A docked ship with attitude hold on fires against the spin for as long as it has propellant. The drum stays off its
  rails meanwhile, and the warp with it.
* **Why**: the ship holds an attitude, and the drum turns. Its thrusters do slow the drum, by torque times time over inertia.
* **Next**: nothing planned. Switch the hold off before warping.

# A wobble stays

* **See it**: `balance`. A heavy load that comes on far from mid length tilts the axis the drum would like to turn about before the weights have
  taken it out: 300 t at x 100 left a wobble of 0.01 to 0.02 degrees, and after 4,000 t on and off it was 0.02 to 0.06. At 0.06 the ports sway by about 0.4 m, and a ship
  sent straight at one missed it.
* **Why**: nothing in the game damps a turning rigid body; a real drum's air and water would. Ships of some tonnes at the ports leave under 0.01 degrees.
* **Next**: the lengthwise weights could move against the wobble. At 0.5 m a second they have enough reach to take out 0.06 degrees in some tens of minutes, by estimate.

# Small pushes are lost while something touches the drum

* **See it**: fire a docked ship's roll thrusters while something is awake on the floor. In a step with contacts the game's collision solver carries the rates in floats: a turn
  of the drum by less than about 1e7 N m does not get through. Thrusters of a docked ship are far below that.
  So are sliding [counterweights](physics.md#counterweights): balancing 300 t and going back, the way back beside a loose probe, left the spin 0.002% slow (`balance`).
* **Why**: Bepu's own bodies are floats. Without contacts, and with everything on the floor parked, the mod turns the drum in doubles.
* **Next**: `HeavyInertia` could carry the lost part over to the next step without contacts.

# The game can stop at extreme warp after much spawning

* **See it**: once in `many-parked`, in a game that had run many other scenarios: `Cannot construct a UniverseTime from NaN`, thrown in the
  game's own `PatchedConic.ClosestApproachSolver` out of `BubbleMergePredicate`. It did not come again in a fresh game.
* **Next**: note the vehicles about if it returns.

# Searchlights: what is not there yet

* **A target throws no shadow into the beam.** See it in the photo list `spotlight`, `beside-the-beam`: the air behind the kitten is as bright as beside it. Its shadow on the floor is
  there. The beam's shader does not read the light's shadow map. A next step is a dark cylinder behind the target, from its place and radius; the push constants are full at 128
  bytes, so that takes a buffer.
* **Glass and translucent things are drawn before the beams**, which add their light over them. Not looked at from a cockpit.
* **By day a beam is faint**: with all the drum's lamps on it shows against the sky and dark floor, hardly against the lit fields (`by-day-across`).
* What is lit is forgotten in a save.
* Not tested: multisampling and other quality settings than the harness's `low` profile, and two drums with lit heads.

# The spin is held to 7.5 rpm

* **See it**: set `maxRpm` in `assets/home2-dims.json` to 12 and put a ball on the floor. It sinks some 30 cm a second.
* **Why**: the game's contacts push two bodies apart by 1.5 m/s at most ([changing the spin](physics.md#changing-the-spin)).
* **Tried**: moving what touches the floor back by what the contacts miss, before every step. It held up to 10 rpm; at 12 rpm things jittered and did not park. Taken out: 7.5 rpm is enough.

# Kittens fall over in a fast drum

* **See it**: walk at 6 rpm or more. At 6 rpm a kitten gets up again, at 7 it stays down.
* **Why**: not looked into further. The legs push as hard as the game lets them, against 9 g at 6 rpm. The window recommends 5 rpm.

# Docking ends

* **Boots on a sled were not tried in the game.** A kitten should stand on a sled's top like on the deck; the code gives it 35 cm more reach there.
* **A cabin feels nothing of its load**: it is kinematic, so it lifts any weight and the drum does not feel the push. Crafts held by the drum (sleds, parked things) pass through a cabin and it through them.
* **A kitten that walks out of a cabin at end B's hub often loses its footing.** In five runs of `elevator-b` at 2 rpm it stood on the deck afterwards once; twice it lay and slid outwards at 1 m/s,
  and twice its jetpack had started and it floated off at 2 to 3 m/s. At end A (`elevator`) it falls too, and gets up again.
  * **See it**: `elevator-b`, the log line "on the hub's deck". The scenario checks that it is out of the cabin, not that it stands.
  * **Why**: not proved. Its up turns by 90 degrees between the cabin's floor and the deck, and at end B the same walk goes the other way round against the spin, so it leaves at the full 2 m/s where end A slows it to 1.1 to 1.5.
  * **Next step**: walk out at both ends with the spin reversed; if the ends change places, it is the spin.
* **Kittens may slide in a cabin near the hub at 1 rpm and less**, by the figures; tried only at 2 rpm.
* **Elevators and the light bar are not saved**: after loading the cabins are down, and after a restart of the game a day lasts 20 minutes again.

# Two drums close to each other

* The park state of a bubble has one drum. A second drum in the same bubble is an ordinary body to it. Not tested; launch the second
  one with some time in between, or higher.

# Not tested

* Other PCs and graphics settings: every number comes from one PC at the harness's `low` profile.
* A drum round a body other than the home body.
* A big craft landing on the floor under its own power.
