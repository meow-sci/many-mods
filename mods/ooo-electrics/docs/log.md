# Update log

## 2026-12-20

* Adopted the shared Blender library and native part exporter for all ten fixtures. The single and twin spotlights use one projector prototype, and the two round markers use one housing. The new `make.ps1` exports authored assembly placement and aim keys while preserving the UV masters. Expanded the stock-light sweep checks to every moving twin subpart.

## 2026-12-19

* Adopted the Out of Power Systems (OOPS) brand and `ooo-electrics` package identity. Native part authoring, distribution and tests use the new package name.

* Enlarged the colored round LEDs to 108 mm and marker strips to 500 mm. Each uses a small native point light for its colored glow; mesh topology and atlases are reused.

* Match stock actuator travel with a full two-second 360° sweep for all four aimable fixtures. See [parts](parts.md) and [game tests](game-tests.md).

## 2026-12-18

* Updated the five [catman service plates](art.md#model-catalogue) with the shared **all the W** print, including
  a yellow lightning-bolt stroke in the W.
* Renamed the native package to Out of Power Systems and updated its [overview](overview.md), [art](art.md) and
  [game tests](game-tests.md) for the OutOfOptions split. Existing part, mesh and material IDs are retained.

## 2026-12-17

* Added the approved catman contractor wordmark to the four tilting light models' [service plates](art.md#model-catalogue) using their existing diffuse atlases.
* Created the standalone Rover Lights bundle with the [overview](overview.md), [parts](parts.md),
  [art](art.md) and [game tests](game-tests.md).
