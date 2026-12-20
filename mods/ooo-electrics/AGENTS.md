# Out of Power Systems

Read the [repository instructions](../../AGENTS.md) and [mod documentation](docs/index.md).

- Use commit scope `ooo-electrics`.
- Keep this a [native asset mod](../../docs/distribution-contract.md#asset-only-mods). The project
  packages assets only. Use stock KSA components and the stock `Lights` editor tag. Keep references to
  other mods confined to optional test scenarios.
- Preserve published part IDs and connector order for saved vehicles. Change the XML, source art,
  exported assets, [part checks](tools/check-parts.py) and relevant [game tests](docs/game-tests.md) together.
- Update the [upgrade map](../../docs/upgrade-ksa/mods/ooo-electrics.md) for new or changed game dependencies.
