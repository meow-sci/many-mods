# Out of Options Rovers (Core): agent notes and constitution

Read the root [AGENTS.md](../../AGENTS.md), the [overview](docs/overview.md), [known issues](docs/known-issues.md) and
[OKF index](docs/index.md). Update feature and scenario docs with code; run Release and the [test guide](docs/game-tests.md).
A red check stays red until fixed or the owner rules on it in writing. Never raise its limit to make it pass.
Every structural docs change gets a line in [docs/log.md](docs/log.md).

- Scope commits `ooo-rovers-core`. The core provides the rover capability to stock KSA and other mods, including ooo-launch-complex.
- Keep wheel, suspension, motor, control and soil physics in `rovers/physics` (game-free). `rovers/game` adapts them to KSA,
  `src/` owns startup, clock pace and the StarMap service. `contracts/` owns the public contract assembly exported by OutOfOptions.
- Everything is a stopgap for native KSA features. See [the exit plan](docs/systems/rovers.md). Contracts speak the game's
  language and hand out no game object or implementation type; see [contracts](docs/contracts.md).
- Physics is deterministic and allocation-free per step. KSA worker-thread hooks must never throw, block, allocate, log per
  step or touch ImGui or the renderer. Never skip physics or block the clock; only active real driving holds its pace.
- Keep part IDs, sub-part order, connector keys and `OutOfOptions*` XML elements stable. Anyone's asset-only mod should work via
  that XML alone; no part id lists or special cases in code. [Parts](../ooo-rovers/docs/rovers/parts.md) and [making parts](docs/rovers/making-parts.md)
  define the contract, and the sample mod and its scenario prove it.
- Official part art, pivots, dimensions and XML live in the [asset pack](../ooo-rovers/AGENTS.md). Keep the core part-free: the shared editor tag, XML registration, [tread atlas](docs/rovers/integration.md#looks) and [rover sounds](docs/rovers/sounds.md) are its only content. Ready-made craft are provided through the native `OutOfOptionsPrebuilt` asset element.
- Version saved data by schema and preserve unknown newer versions. Keep rover state in native XML. OutOfOptions writes only `ooo-rovers-core-tracks.bin.gz` beside saves.
- Maintain the [feature list](docs/features/rovers.md), [open issues](docs/rovers/known-issues.md),
  [upgrade map](../../docs/upgrade-ksa/mods/ooo-rovers-core.md), and [tests](docs/game-tests.md) with every change.
- Tune and debug headless first ([rovers-lab](docs/rovers/testing.md)). In KSA script full scenarios and shot lists. Proving-ground,
  cart and shared camera scenarios run with ooo-launch-complex using its test guide.
