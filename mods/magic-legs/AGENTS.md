# Magic Legs

Read [the repository instructions](../../AGENTS.md), [overview](docs/overview.md) and [physics](docs/suspension.md). Scope commits to `magic-legs`.

* Keep the stock part ID and narrow XML patch. The owner wants the default 65 MPa even when Core starts authoring its own value. Repeat soft and hard drops before changing defaults.
* StarMap supplies the console and physics. Keep tuning in Mods > Magic Legs > Settings and the Suspension HUD. HUD geometry and terrain marks persist separately. Do not require a separate settings file. Keep the solver game-free and independent of rovers.
* Keep the stock deploy animation in charge of rest poses. Check foot and piston keys, cylinder and sphere dimensions, contact pressure units and the physics hooks against each game pin. See [touchpoints](../../docs/upgrade-ksa/mods/magic-legs.md).
* Rebuild the [contact atlas and masks](docs/marks.md) together with `node tools/vehicles.mjs` from this folder. Keep Magic Legs independent of EVA and rover assemblies.
* Run the [game-free and live checks](docs/game-tests.md). Record unresolved behaviour in [known issues](docs/known-issues.md).
