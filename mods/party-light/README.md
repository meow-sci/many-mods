# Party Light

A small surface-mounted light that shines in any colour you like. It runs on the vessel's batteries and goes
dark when they are empty.

The part is **Party Light** in the editor's Lights category. Its colour and power draw are set in
`PartyLight.xml`:

```xml
<PartyLight R="255" G="0" B="200">
  <Consumed Watts="100" />
</PartyLight>
```

`R`, `G` and `B` are 0 to 255. `Consumed Watts` is what the light draws from the batteries every second it is on; more
watts make it brighter and reach further (100 W matches the stock floodlight).

Party Light is also the meow sci sample of a fully custom part module: see [docs/overview.md](docs/overview.md).
