# Changelog

Stable releases of `home2`, generated from Conventional Commits (see AGENTS.md).

## 1.9.0 (2026-12-25)

Changes since [`home2-1.6.0`](https://github.com/meow-sci/many-mods/compare/home2-1.6.0...home2-1.9.0).

### Breaking changes

- the drum gets a spine, four spokes at both ends and weights on cables (929c7d1)
- ships dock to sleds that ride along the end of the drum (17bf5e5)

### Features

- no more A and B plaques on the spokes (b82b64e)
- buttons point the spinning drum's axis, and its weights take a wobble out (97d490c)
- both ends have docking sleds and elevators, named A and B, and a test ship can start docked (4138205)
- the vehicle editor's room, light and camera grow until the drum fits (6ab976f)
- elevators carry whatever stands in them, ladders at the hub, lamps that stay off the farmland, and a disco (a7e3000)
- a camera that turns with you, sled buttons, an Elevators tab, safety lights and larger counterweights (f269dc2)
- road lights along both sides of every road, and one block of five red lamps where a tube's weight is (1fff44c)
- the drum spins up to 7.5 rpm, and a red text says why not to go over the recommended spin (6fb2a20)
- lit road lights shine, and red ones glow over each floor counterweight (2d1eaed)
- square spokes, hubs, the spine with its light bar and searchlights, sleds, elevator cabins and ladders drawn (5ca3a48)
- kittens stand and walk on the outside of the docking end (9bdc88c)
- ladders in the elevators (b4e1927)
- elevators to the hub, magnetic boots on the deck, and window tabs for docks and lights (4d72705)
- farmland with lanes where the light panels were, concrete roads with lights in them (cf7fc0b)
- a light bar with its own day, road and tube lights, and a turntable that serves the docking sleds (2519f2d)
- the drum turns up to 20 rpm, 100 g at the floor (cddc1fa)
- work out which road lights and tube lamps are lit (8246473)
- searchlights on the drum's axis follow what is picked, with beams in dusty air (21902cf)
- the camera stays on the drum's floor and no longer clips through it when you look around low (040eb4e)

### Fixes

- the window says that floating things drift to the floor (154bf30)
- a drum launched at 20 rpm keeps 20 rpm, and small worlds cap the spin at what is safe (d6e25b7)
- a sled saved on its way goes on to its place after loading (2a554ad)
- the camera is held by the ground alone, and the lip at the drum's end is ground too (3680b0e)

## 1.6.0 (2026-12-24)

Changes since [`home2-1.3.0`](https://github.com/meow-sci/many-mods/compare/home2-1.3.0...home2-1.6.0).

### Features

- the drum is 700 m long, and sliding counterweights keep it balanced (b373ef9)

### Fixes

- the window warns that a landing can kill a kitten from 10 m up (56dfbd3)
- thrusters turn the drum by its true inertia, and nothing matches a ship's spin for docking (858a876)

## 1.3.0 (2026-12-24)

First release of this mod from the many-mods repository.

### Features

- warn before a pop up that would break or kill something (09b0c1c)
- docking, spin control, test balls, pop-up flights and the HOME2 window (c1bfcf3)
- kittens walk the drum floor, and any number of things at rest keep full time warp (58a1eef)
- the finished drum model with two docking ports and a lit interior (936a760)
- spin gravity on the drum wall, with full time warp for things at rest (41534ad)
- model an O'Neill cylinder with a spoked docking hub and an open end (7126872)

### Fixes

- **ooo-rovers-core:** the driving HUD never shows orbital speed for a rover thrown off a station floor (5ad84fb)
