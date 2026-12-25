# Update log

## 2026-12-25
* **Create**: [The editor's room](editor.md): the vehicle editor's room, lamps and camera grow with the drum. New game test `editor-room`, command `home2.editor`.

## 2026-12-24
* **Update**: [The elevators](docking-end.md#elevators) have bodies in the contact solver and carry what stands in them; ladders from the hub to the spokes' outside; [the lamps at the ends](lights.md#pillars-at-the-ends) have shades that keep their light out of the drum; the searchlights' [disco](searchlights.md#disco).
* **Update**: [The docking end](docking-end.md): sleds stop for what is in the way and nothing makes room by itself, elevators half way up the spokes' sides with a sunk hub and ramps, hold and stop; [lights](lights.md): the bar's modes and lit angle, safety lights, pillars at the ends; [the two cameras](physics.md#the-camera-and-the-floor); an Elevators tab in [the window](window.md); larger [counterweights](physics.md#counterweights).
* **Update**: [The lights](lights.md): road lights in two rows along the sides of every road, the lamps on the tubes side by side and the only mark of a weight there. [Game tests](game-tests.md#last-run) has the full run with the spine.
* **Update**: The drum turns up to 7.5 rpm and the window warns in red over the recommended spin: what the contacts can hold, how fast kittens can walk, and what happens to things that come off, in [physics](physics.md#changing-the-spin); two [known issues](known-issues.md#the-spin-is-held-to-75-rpm).
* **Create**: [The docking end](docking-end.md) and [the lights](lights.md); [counterweights](physics.md#counterweights) on cables with new figures, the Docks and Lights tabs in [the window](window.md), new game tests `docks`, `elevator`, `deck`, `lights`, `window-docks`, and `dock-inside` is now `dock-far`.
* **Update**: [Art](art.md): the new shape (two like ends with square spokes and hubs, the spine, cables), the table of pieces the code places with their axes, the aprons at the floor's ends, larger tube lamps.
* **Update**: [Sleds](physics.md#sleds) in physics and game tests: how a sled joins the drum and leaves it, first measurements.
* **Update**: [Physics](physics.md#the-camera-and-the-floor) has how the camera is held on the floor by the game's own terrain rule; new game test `camera-floor`, shot list `camera`, command `home2.camera` and [known issue](known-issues.md#the-camera-on-the-floor).
* **Create**: [Searchlights](searchlights.md): who gets which head, the light, the beam and its cost. New game test `spotlight`, a photo list of that name, and [known issues](known-issues.md) of the beams.
* **Update**: [Art](art.md): farmland on the three strips that were light panels, concrete roads, and where the road lights and tube lamps are in the dimensions file.
* **Update**: The drum is 700 m long and has [counterweights](physics.md#counterweights): how they are worked out, their limits, what was measured. New game tests `balance` and `balance-dock`, new known issue about a wobble that stays, [art](art.md) of the tubes, columns, weights and lamps, and the [Balance tab](window.md).
* **Update**: [Physics](physics.md#thrusters-and-the-drums-inertia) has how the drum turns by its true inertia, and [docking](physics.md#docking) that nothing in the mod helps it. New [known issues](known-issues.md): attitude hold and warp, small pushes beside contacts, a rare stop of the game.
* **Update**: Results in place of the gaps in [physics](physics.md): flying in, docking, changing the spin, balls, pop up and what a landing breaks, rovers. [Game tests](game-tests.md) has the last run and `run-all.py`.
* **Create**: Bundle created with the mod: [overview](overview.md), [physics](physics.md), [the window](window.md), [art](art.md), [game tests](game-tests.md) and [known issues](known-issues.md). Touchpoint map: [docs/upgrade-ksa/mods/home2.md](../../../docs/upgrade-ksa/mods/home2.md).
