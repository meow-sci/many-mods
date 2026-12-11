# Party Light: agent notes

Read the root [AGENTS.md](../../AGENTS.md) first. Mod knowledge: [docs/index.md](docs/index.md), starting with
[docs/overview.md](docs/overview.md).

- Commit scope: `party-light`.
- Party Light is the minimal sample of a custom `ModuleStateful` part module defined in XML. Keep it minimal:
  no UI, no save data, no extras unless Alex asks.
- Never rename the part id `PartyLight`, the subpart id `PartyLight_Lamp` or the XML element `PartyLight`:
  saved craft reference them.
- The four Harmony postfixes in `src/Hooks.cs` are the whole integration; a KSA upgrade re-checks each target
  against the decompiled sources (see "KSA upgrades" in docs/overview.md).
