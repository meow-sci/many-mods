# Update log

## 2026-12-20 — Equipment placards

* Replaced all projector housing Catman plates with the approved OOPS R03.3 shared placard. Reused the simplified stainless hex head across the entire catalogue and retained the small marker housings without branding. The square placard reads from the rear. Refined the gray cast housing with fine scuff marks and UASTC encoding, verified with the native studio across solar angles and three bodies.

## 2026-12-20 — Final acceptance

* The fifteen-part design received visual approval and passed 9,199 native KSA scenario steps, including the standalone and four-package integration runs.

## 2026-12-20

* Unified the 250 mm strip marker housing into one continuous chamfered dark metal casting with integral lens and fastener seats. Added dedicated weathering and abrasion to the projector casting surface. The shared strip lens, native placement and mounting envelope are retained. Live game checks await design approval.

* Simplified the projector housing to two directly mating castings with one seam and matching 0.7 mm chamfers. The common bracket has a straight tapered side, one connected foot and ear, and the same chamfer. The optical module envelope, hinge, fasteners and lattice remain consistent. Live game checks await design approval.

* Replaced the previous marker and white strip designs with one 250 mm five-die marker strip in amber, red, green, blue and warm white. Retained the Amber, Red and short white IDs, removed the 400 mm white strip ID, and updated the shared strip model, lens maps and native scenario definitions. Replaced socket fasteners with solid 304 stainless hex heads and revised the bracket finish. Live game checks await design approval.

* Unified visible socket bolts across all relevant light fixtures as one scaled, linked prototype. Removed the prior decorative bracket-side detail and secondary sole plate, and authored asymmetric chipped rear fins. The single cast foot rests on the mounting plane. Simplified the lamp face by removing the corner bolts and protective bars, and finished the optic ring and pivot bushing in charcoal. Removed the connector spacer's raised face details and retained its plain joining body. Static and native checks cover the 80 remaining shared bolt placements.

* Replaced the former flood bars with four- and six-head modular headlight bars under their existing IDs. The five aimable lamps use the same front housing, rear cooling cassette, spacer geometry and bracket/pin hardware, exactly 125 mm per head. Added the eight-head 1 m variant, production blueprints, native scene tests and a common studio showcase.

* Expanded the round marker range to amber, red, green, blue and warm white. All five use one housing and one lens mesh with five diffuse maps and three shared material maps. White projected lights use 2700 K illumination.
* Unified bracket and pivot geometry across the four aiming fixtures. The twin's shared projector housings join through a short central bar. Every fixture uses two separate bracket feet, direct pins and a stationary collision guard. The Blender clearance check verifies the continuous sweep.
* Extended the standalone `stock-lights` scenario to 547 steps and added the 161-step `marker-colors` scenario for individual RGB, power and switch validation. Both passed alongside the existing `marker-night` scenario.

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
