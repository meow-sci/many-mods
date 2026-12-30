# SurfaceMarks

This .NET 10 project has no KSA, StarMap or mod references. Each consumer ships its own private
`MeowSci.SurfaceMarks.dll`. See [assembly resolution](../../docs/shared-code.md). Include this project in
the consumer solution and `libs/SurfaceMarks/**` in its release workflow.

* ContactPolicy assigns one owner to a contact and computes stable spatial variation. Kitten EVA takes
  precedence, then any wheel, then the remaining vehicle contacts. The game adapter reads component names.
* One Small Step and Magic Legs use the precision split, mark geometry, fixed-capacity trail, overlap
  grid and versioned MarkArchive. Each supplies its own generated coverage lookup and save identity.
* Rovers Core uses the eligibility and variation logic. Wheel slip, terrain chains, the tread shader and
  the rover save codec remain local to Rovers Core.
* Blasto uses ContactPolicy.SiteSeed for its version 1 patterns and shares MarkCell with the wear grid.
  SearchStart and the eight corners cover candidates within half a cell. Blasto keeps its own body
  filter, exposure accumulation, non-evicting history, JSON sidecar and terrain material renderer.

Run the Blasto, One Small Step, Magic Legs and Rovers Game headless tests from their respective solutions.
The joint acceptance check is documented in [Magic Legs](../../mods/magic-legs/docs/game-tests.md).
