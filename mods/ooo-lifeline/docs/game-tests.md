---
type: Verification
description: Repeatable game-free and orbital tests for the tether prototype.
---
# Verification

From the repository root build `dotnet build mods/ooo-lifeline/OutOfLifeline.slnx -c Release` and run `dotnet run --project mods/ooo-lifeline/tests/HostChecks.csproj -c Release --no-build`. Run `python mods/ooo-lifeline/tests/check.py` for GLB dimensions, triangle budgets, picking and texture headers. The fixture exercises the pinned BEPU solver with two dynamic masses, a radial launch and sustained acceleration. The sleeve test measures allocations after construction.

Run `harness/ksa-agent --mod ooo-lifeline setup`, then `launch` and `run mods/ooo-lifeline/tests/game/scenarios/<name>.json` with the same mod selector. Stop the isolated instance after testing.

- **spool** checks blocked and visible destinations from the outlet, targets an EVA and then switches to a vessel rail. Move the second vessel out of reach during rewind. Check for one reservation, payout beyond 50 m and an active shared bubble after save and reload. In the 57.46 m test the solver counter advanced from 26 at launch to 96 after latch and 113 after reload.
- **save** puts an incoming spool line and an outgoing anchor line on one kitten. Save, release both, load and verify the two restored lines and the 13.5 m reel request. Inspect the source roots in the harness save’s universe.xml. HardwareChecks also exercises the native XML mapping in isolation. To check cross-session loading, restart the harness, load lifeline-cross, release both lines and save under a new name. Loading the two saves in turn restored two links and zero links respectively.
- **eva** uses lifeline.eva on the controlled test cabin, lifeline.open on the EVA, lifeline.clip with zero-based nearby indices and extra length, lifeline.state for line count, latch, solver steps and geometry, then lifeline.release. It checks two anchors, an explicit replacement and additive clipping. The open command accepts popup=true for the native menu.
- **quick** clicks the split launcher, checks obscured versus visible rails on the truss, clips a visible tag, switches to the map and back, moves the existing length slider to its limit, unclips, then casts four lines and tests simultaneous opposite reel commands. Run on the default low profile with a fresh HUD layout.
- **truss** joins a capsule to a free-floating structural girder. Its eight rails include all four sizes, with front and rear rails coincident on the top projection. Check both callout pages and the eighth connection.
- **vessels** places separate cabins in orbit with different velocities. lifeline.bridge takes from and to names and one-based start and end numbers. Actions open, clip, read, compact and release share the production state. lifeline.profiler reads native rows and shared GPU passes while recording. Inspect the captured source, line and compact views.

- **reach** starts from the default HUD placement, resets tuning, checks a distant vessel, then clips an EVA and a vessel farther than 10 m away. Dragging the real slider to 1 m must hide both sets of destinations without dropping the latched lines. Resetting tuning should restore both searches and 25 m.
- **partial** starts with two latched sleeves, then adds the third and fourth separately with time running. Start with a fresh profiler and compare the three Step averages, allocation counters, clip counts and triangle counts.
- **perf** starts with the profiler closed, places an EVA twice to cancel initial drift, connects four rear rails and reads the profiler after 5, 15 and 27 wall seconds. Use a fresh game for each build. Compare Step + Sweeps + Map in the later windows. Contacts and Sight are nested. Check the triangle count and latch state before interpreting times. The interactive harness may run at different simulation rates.

- **warp** places two seven-part cabins in equatorial orbit, latches a taut line and requests an hour at maximum speed. Compare solver counts, part counts and separation at warp exit, after two seconds at 1× and after save/load.
- **warpeva** puts four lines on a truss with a launch vehicle nearby, requests four hours at maximum speed, resumes 1× and reels one line to 16 m. Start in a fresh system. Stock warp stops can interrupt time.advance. Avoid forcing warp past a life support warning.

For a local paired CPU comparison with history available, run `python mods/ooo-lifeline/tests/compare.py` after the Release build. It compiles the original playtest sources in a temporary namespace, alternates measurement order and checks 6,400 moving cable updates per scene. Compare playtest routing and current scalar versus batched nodes separately, because penetration recovery can change the paths of contacting sleeves. The 4,096-shape case is sparse, while three and five ships deliberately overlap rotated boxes throughout the cable volume. These isolated scenes omit Gather, rendering and BEPU.

Use `python mods/ooo-lifeline/tests/compare.py --previous` to compare the batched path at 67d2e93d against this build. The same endpoint sequence goes to each implementation in alternating order. Run `python mods/ooo-lifeline/tests/compare.py --exhaustive` for the same motion with a reference solver that casts every segment. These variants build a local test executable with extra reference code. Rebuild the solution normally afterward. No reference code goes into the mod.

Read `sleeveRms` in lifeline.state for the instantaneous RMS speed of the 23 interior nodes in the translating anchor frame in metres per second. It uses the stored post-contact displacement of the last fixed tick. Compare a settled EVA with a moving suit. A rotating ship can drive the sleeve even with little translational movement. The host fixture separately checks glancing and direct impact, sustained friction, release and a translating, rotating contact.

The close view now submits 624 sleeve triangles and two 310-triangle clips per EVA-to-rail line. Expect 2,488, 3,732 and 4,976 triangles in partial. Earlier measurements with one clip per line are historical.

## Regression notes

Inspect the mounting seam with the EVA facing north and its up axis vertical. At 1.55 m and 22° field of view, orbit to 11.6° azimuth for a profile, 37° for the near edge and 90° for the ring. Check at one second and again after an idle cycle. The pack moves relative to the red plate. Look for daylight at the seam and check that the carabiner still passes through the eye.

The hatch can impart enough drift for an unprotected EVA to hit the cabin during the rapid change of rail. If the EVA disappears, inspect the harness damage report. The eva, spool and save tests place the craft again after the first physics tick to isolate attachment behaviour from hatch drift.

The original EVA scenario exposed a load spike after retargeting behind the capsule. With harness protection enabled for diagnosis the engine reported ExcessiveGForce. As the moving clip cleared a collider the route added a large detour in a single step. Throw now measures the initial route and TakeUp amortizes added path error. The same test passed with ordinary damage active and 0.35 m of travel on the metre bar. HostChecks verifies the temporary allowance falls to zero and direct outward acceleration gets no added slack.

The default map and quick panel report their measured content and panel heights in lifeline.hud. The scenario checks the scrolling flag in both modes. An additional manual run checked resizing to 1.22 times the base scale, right-click reset, moving the panel and toggling the icons off and back on from Mods. See [contact measurements](contacts.md).

## First build measurements

On KSA 2026.12.16.6121, the three initial orbital scenarios passed. A compact HUD with one vessel link over 23 samples averaged 0.0263 ms for Step, 0.0626 ms for Sweeps and 0.0258 ms for Map. Each reported zero managed bytes per frame. This excludes worker physics, expanded searches and GPU rendering. GPU times are scene-wide. An 80 px drag added 2 m in a separate pointer test.

For a stress test, copy the Clamps hold-test vehicle to a disposable harness save. Replace its four clamps with OutOfOptions_TetherAnchor500 at X = -6.5 and remove their Release decoupler data. At 410 km over Earth, place an EVA about six metres north and three metres below the vehicle centre. Attach to the second nearby rail, wait for latch, then stage the four liquid engines and two solid boosters. With harness damage reporting and temporary protection, one full-throttle run saw a 7.58 m line reach 7.77 m then return to 7.51 m. The harness recorded ExcessiveGForce and Collision. With damage enabled, similar burns lost the EVA. Protection is a diagnostic feature of the harness only.

For a lower-acceleration comparison, move both SRBEMotor controllers to sequence 4 in the disposable save. Start the suit 0.000055 degrees south and 1 m above the vehicle centre, use the first nearby anchor and command the four liquid engines to 20% throttle. At about 1.38 g with normal damage enabled, the 6.69 m line reached 6.87 m. Separation fell to 6.36 m and then 5.61 m after cutoff with the kitten still attached. These are sampled distances, not bounds on the instantaneous load.

In manual testing, move just beyond the configured initial reach, verify the EVA menu button disappears, then detach via Mods. Test a click, a drag, right-click cancellation, overlapping anchors and page changes. Compare an unlinked vehicle in the same scene. Exercise thrust and look for a stock hull impact without teleportation.

## Orbital warp

KSA 2026.12.16.6121, low profile, 30 FPS cap. For steady rates use the warp scenario's two cabins with 3 m extra line. Reload the same save for each measurement and run a paired control with the line released. Allow 0.85 seconds to ramp, then sample time.get twice about 1.65 seconds apart. Divide simulated time by player time. These are achieved multipliers on the test machine.

| Requested | 52e1b534 linked | Coast linked | Coast released |
|---:|---:|---:|---:|
| 120× | 118× | 118× | 116× |
| 600× | 537× | 578× | 588× |
| 3,600× | 1,020× | 3,484× | 3,478× |
| 86,400× | 1,127× | 82,676× | 82,870× |

With the same EVA save and maximum speed selected, four lines took 18.450 s to pass a two-hour target on 52e1b534 and 0.633 s with coast enabled. Releasing them took 0.634 s. The last frame can overshoot the target. Actual simulated seconds were 7,210, 8,738 and 8,735 respectively. Link installations fell from 1,731,532 to 32. The cumulative steps field counts link installations, coasts counts substituted substeps, and carries counts the subset with a common rotation. Compare differences across samples.

A fresh two-cabin run with an 86,400 s target advanced 101,505 s in 0.775 s. Both cabins retained seven parts. The measured span was 18.64370 m before warp, 18.64319 m after, 18.64323 m after 1× and 18.64320 m after reload. A separate EVA save stopped at about 31,645 s of game time even with every link released. The mod leaves game warp stops alone.

Two 600× controls exercise the branch selection. With 5 m of slack between the first rail of each cabin, 30 free substeps ran without a common rotation and the span changed from 18.640 to 18.651 m. Setting Cargo to 7,664.5 m/s before casting while Tug remained at 7,663 m/s produced 62 native link installations and zero coasts in 1.028 simulated seconds. The line remained attached at 22.48 m of 23.65 m.
