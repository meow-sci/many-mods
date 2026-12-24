---
type: Validation Guide
title: Testing Floaty McFloatface in the game
description: The test vehicles, the floaty.* bridge commands and what the sardines, indicators, cabin, puff, cabin-view, swap and messages scenarios check.
tags: [testing, harness, scenarios, ksa-agent, validation]
resource: ../tests/game/
generated: { by: claude-code/opus-5.5, at: 2026-12-10T02:30:00Z }
status: stable
---

# Harness layer

`ksa-agent.json` deploys the mod and the test vehicles in `tests/game/vehicles/`. `floaty-pod-1` is a Floaty pod
with the Floaty interior and nothing else (a copy of the stock simple capsule with its root and internal swapped and
the window subparts dropped). `floaty-pod-rcs` is the stock Gemini 7 with its capsule and interior swapped for the
Floaty pod and interior (from `floaty-pod-1`) and the launcher's interstage and first-stage engine dropped: the pod on
the service module and its transtage, which carry RCS (the pod has none), for the `puff` scenario. `stock-pod-rcs` is
`floaty-pod-rcs` with the stock Mk1 pod and interior ids back and no crew in its seats (the files' named kittens are
killed by any `vehicle.spawn replace` of a crewed vessel in an earlier run), for the `swap` scenario.

# Bridge commands

| Command | Params | Result |
| --- | --- | --- |
| `floaty.state` | | `partsLoaded` per part id, the view switches, the spawner (`status`, `statusIsError`, `pending`, `spawnedTotal`, `wakeCount`), `windowVisible`, `windowTarget`, `windowIndicator`, `size` (the Size slider), `indicators` (key, name, part), `pods` (id, situation, onRails, controlled, loose), `loose` (id, part, situation, onRails, isDebris, mass, scale, pod, positionPod, insideHull, relativeSpeed) and the totals `looseCount`, `looseInsideHull`, `maxRelativeSpeed`. |
| `floaty.spawn` | `vehicle`, `indicator`, `count`, `at`, `still`, `size` | Releases one press of an indicator (default the window's) into the vessel, or the window's target: one part at the spawn point, as a press does. `at` ([x, y, z] in the pod frame, then `count` of it, 1 to 6, 0.3 m apart along y) and `still` (no drift, tumble or random turn) are for close-up pictures. `size` (0.1 to 3) overrides the window's Size slider. |
| `floaty.clear` | `vehicle` | Destroys the loose indicators near that vessel, or all of them. |
| `floaty.view` | `floaty`, `every`, `keepAwake`, `window`, `indicator`, `size` | Sets the switches, the window's indicator, its Size slider (clamped to 0.1 to 3) and its visibility. |
| `floaty.light` | `on`, `intensity`, `color`, `reset` | Sets the Floaty cabins' light and returns `on`, `intensity`, `color`, `lights` (room lights following it) and `modules`: every light module of every Floaty vessel (part, type, active, intensity, range, color, disableInIva). Also in `floaty.state` as `light`. |
| `floaty.crew` | `vehicle`, `count` | Seats roster kittens (or new ones) in the empty seats of the vessel named (any vessel, a stock pod too) or the window's Floaty pod, as the game's crew assignment does, and returns `seated`, `results` and each seat's kitten. `vehicle.spawn` makes the pod uncrewed; the kitten colliders are there whether or not anyone sits in them. |
| `floaty.puff` | `vehicle`, `direction`, `seconds`, `stop` | Fires the vessel's RCS as a held puff button does (`forward`, `back`, `up`, `down`, `left`, `right`; `seconds` default 0.5, at most 10), or stops it; returns `available`, `hasRcs`, `canTranslate` (false while the comms rules lock translation out), `authority` (`Vehicle.Authority`), `firing`, `direction`, `flag`, `puffs`, `firedSteps`, `problem`, the flight computer's `rcsMode` and `manualThrustMode`, the player's `heldFlags` and `workerFlags` (what the last physics step read). |
| `floaty.view.cabin` | `vehicle`, `show`, `view`, `next`, `previous`, `at`, `look`, `up` | Opens (`show` true, on `vehicle` or the window's target) or closes the cabin view window, picks a vantage point (1 to 10) or steps through them, or looks from `at` at `look` (pod frame, until the next pick) to try a new one, or sets the drag-to-look turn (`yaw` right, `pitch` up, degrees); returns `available`, `shown`, `vehicle`, `view`, `name`, `size`, `yaw`, `pitch`, `dragging` (a drag on the picture is turning it), `problem`. |
| `floaty.swap` | `vehicle`, `swap` | Reports on the vessel (default the controlled one) or, with `swap`, queues the Floaty Pod button's swap; returns `vehicle`, `kind` (Stock, Floaty, None), `situation`, `controlled`, `requested`, `canSwap`, `reason`, `pending`, `status`, `statusIsError`, `swapCount`, `lastBuilt`, `seats` (seat, part, kitten, kia) and the roster's `kia` and `onMissions` counts. |
| `floaty.camera` | `unlock`, `speed`, `place`, `vehicle`, `at`, `look`, `up` | Unlocks or locks the IVA free camera (fails with the reason outside IVA), or with `place` does what **Place Camera in IVA** does for that vessel (default the window's target; `at`, `look` and `up`, pod-frame `[x, y, z]`, aim it elsewhere), and returns `available`, `enabled`, `canEnable`, `reason`, `speed`, `lastError`. Also in `floaty.state` as `camera`. |

Collider wireframes: `reflect.set KSA.Program.ShowPhysicsDebug true` and `KSA.Program.DrawColliders true`, then a
`shot` with `ui` (the wireframe is drawn only while the interface is visible).

On KSA 2026.12.16.6121 (2026-12-24) all scenarios below pass, step counts as on 6067. The no-signal refusal was seen in the game for the first time, by hand with a scratch craft (`floaty-pod-rcs` with a small probe core and empty seats) behind the Moon: `authority` `NoSignal`, a puff does not fire, it fires with Require Signal off, and stops when the rule comes back; with a crew aboard the same craft keeps full control there.

# The sardines scenario

`tests/game/scenarios/sardines.json`, about 50 s: spawns `floaty-pod-1` as "Floaty" in a 300 km orbit at local
noon; checks all four parts loaded; releases four tins (four presses: A, B, A, B) and checks each is debris of 0.06 kg, inside the hull, slower
than 0.5 m/s relative to the pod; waits 25 s and checks all four are still inside, then 10 s more with Keep
Awake; pictures through the window (Chase camera, azimuth 180, elevation -50, 0.55 radii), the collider wireframe
from the side and the end, the cabin hidden and shown, and the window; clears and checks no tin is left.

First run (2026-12-09, KSA 2026.11.25.5949): all expectations passed; after 25 s the fastest tin moved at 0.025
m/s relative to the pod and every tin was inside. In longer manual runs tins changed direction against the
colliders and slowed from 0.15 m/s to about 0.01 m/s over 25 s.

# The indicators scenario

`tests/game/scenarios/indicators.json`, about 70 s: checks the indicator parts loaded; presses each
yarn colour once and checks three balls, then the kiwi, shark, kiwi shark, teddy and Wide Dean once each and checks one,
each debris of the right mass and inside the hull; releases one teddy, kiwi
shark, shark, kiwi half and yarn ball and checks all five are still inside after 25 s; sets the Size slider to 5
(clamped to 3), then 2, releases a teddy and checks its scale 2, mass 0.72 kg and that it is inside, and resets to 1;
then holds one of each still outside
the pod (`at`, `still`) and takes close-ups (`closeup-*` shots: yarn, kiwi face and skin, shark, kiwi shark face and
back, teddy front and back, Wide Dean front, below and back) for judging models and textures; shows the window with the kiwi shark picked; clears.

First run (2026-12-10, KSA 2026.11.25.5949): 122 of 122 steps passed; after 25 s the fastest plushie moved at 0.039
m/s relative to the pod. The sardines scenario still passes (74 of 74). With Wide Dean (2026-12-10): 188 of 188.

# The cabin scenario

`tests/game/scenarios/cabin.json`, about 20 s: spawns `floaty-pod-1` at local midnight and takes control; checks
the cabin light starts on at 0.30, that exactly one light follows it, that the room light is active although the
pod's lights are off, and that the face-fill lights keep 0.5; checks the free camera refuses outside IVA with
"Enter IVA camera mode first."; in IVA, with a teddy floating, takes `iva-light-*` pictures at stock (0.05), default,
bright (2.0), pink and off; unlocks the free camera, checks the controller is `UnlockedIvaController` and the mode
still IVA, moves it to the hatch end looking back (`iva-free`), returns to the seat and checks the stock
`IVAController` is back (`iva-seat`); shows the window; from orbit, clicks **Place Camera in IVA** in the window
(`ui.pointer` at `floaty.state`'s `ui.PlaceCamera`) and checks the mode is IVA and the free camera unlocked
(`iva-placed-window`, then `iva-placed` without the window), then hands the seat back.

First run (2026-12-10, KSA 2026.11.25.5949): 73 of 73 steps passed. With Place Camera in IVA: 94 of 94; the
indicators scenario 147 of 147 and the sardines scenario 77 of 77 with one part per press. With the 1.3 default size and the Size slider: indicators 164
of 164, sardines 77 of 77, cabin 94 of 94.

# The puff scenario

`tests/game/scenarios/puff.json`, about 40 s: spawns `floaty-pod-rcs` as "Floaty" in a 300 km orbit; checks it has
RCS and the hooks are in; sets the player's flight computer to RCS off and Pulse (`reflect.set`); puffs forward for
1 s and checks, while firing, `TranslateForward` in the physics step's inputs with RCS on and Direct, then after,
nothing firing and RCS off and Pulse back, and a still teddy (spawned at -0.05, 0, -0.5) drifted aft (x below -0.15);
then back, up, down, left and right each for 0.6 s, checking the flag and that the teddy drifts the opposite way
(for back it is released at x = -0.4 and must pass -0.25: the instrument panel is only about 20 cm ahead of -0.05,
and on KSA 6067 a teddy released there reaches it within the check's 1.5 s and bounces back); then shows the window, holds the mouse button down on UP (`ui.pointer` at `floaty.state`'s `ui.PuffUp`) and checks
`TranslateUp` fires, takes `puff-window`, lets go and checks it stopped and the settings are back.

First run (2026-12-10, KSA 2026.11.25.5949): 134 of 134 steps passed; a 1 s forward puff moved the teddy 0.65 m aft
at 0.12 m/s. Sardines 77 of 77, indicators 188 of 188 and cabin 94 of 94 with the puff hooks in. On KSA
2026.12.7.6067 (2026-12-11): 134 of 134 with the back teddy moved aft; the uncrewed craft reports `authority`
`None` and still puffs ([KSA 6067 review](ksa-6067-compatibility.md)).

# The cabin-view scenario

`tests/game/scenarios/cabin-view.json`, about 30 s: spawns `floaty-pod-1` in a 300 km orbit, seats two kittens and
lets five indicators float still; shows the window and clicks the **Show Cabin Viewport Window** switch (`ui.pointer` at
`floaty.state`'s `ui.CabinView`), checks the view is shown on "Floaty" at vantage point 1 (`cabin-view-window`, the
view window beside the Floaty window); clicks `>` (2), `<` twice (wraps to 10) and `5` (`ui.ViewNext`, `ViewPrev`,
`View5`) and checks each (`cabin-view-5-window`); takes `cabin-view-01` to `-10`, one per vantage point (crop the
view window, 720 x 450 at (264, 74) in a 1920 x 1080 shot, and `image sheet` them); clicks the switch again and
checks it closed. The `<`, numbers and `>` are in the Cabin View window, so their points (`ui.ViewNext` and so on,
and `ui.CabinViewPicture`) are read from `floaty.state` after it opens. Drag: the pointer pressed on the picture
and moved to `View8` and then `View10` (down and right), checked turning (`dragging`, yaw above 5, pitch below -5),
let go (the turn stays, `cabin-view-5-turned`), and `5` clicked again snaps back to 0.

First run (2026-12-10, KSA 2026.11.25.5949): 92 of 92 steps passed; cabin 94 of 94, puff 134 of 134, sardines 77
of 77 and indicators 188 of 188 with the new region. With the mod's own window and drag-to-look: 123 of 123 (a drag
across the picture turned it 48 degrees right and 43 down); the window's crop is no longer fixed, so judge the
whole shots.

# The swap scenario

`tests/game/scenarios/swap.json`, about 15 s: spawns `stock-pod-rcs` as "Swapper" in a 300 km orbit, seats two
kittens (`floaty.crew` with `vehicle`), checks it is a stock pod that can be swapped; swaps it (`floaty.swap` with
`swap`) and checks it is now a Floaty pod with the Floaty interior, still controlled, the same kittens in the same
seats, the roster's killed and on-mission counts unchanged; logs altitude, speeds and masses before and after; opens
the cabin view on it (`floaty-after-cabin`); turns Keep Awake on (`floaty.view keepAwake`, no longer in the window) and releases a teddy, which takes the pod off rails
at every physics step; swaps back and checks the stock pod and interior, the same kittens, the counts and the teddy
cleared; with the main engine switched on at full throttle (`vehicle.engine`) a swap is refused.

First run (2026-12-10, KSA 2026.11.25.5949): 80 of 80 steps passed; inertial speed 8153.06 m/s and mass 9606 kg
before and after. Rerun on a game that already ran it, the counts and kittens still hold (a stale `swapCount` is why
it checks `status` instead). The harness reads the pod's situation between physics steps, after the game put it back
on rails, so it cannot see the off-rails state the swap ran in; `wakeCount` shows Keep Awake at work.

# The messages scenario

`tests/game/scenarios/messages.json`, about 75 s: on `floaty-pod-1` with the window shown and Size at 3x, a teddy
is released twice in a row and the second is refused (something in the way of the spawn point); checks the status,
takes `message-shown` (the warning in the footer, one scrollbar: the body's) and, 2.5 s later, `message-gone` (the
footer empty). Then sixteen releases at 1x, 3.5 s apart, from the one spawn point: at least 12 must go ahead and all
stay inside the hull (`many-more`). The `sardines` and `indicators` scenarios wait 3.5 s between back-to-back presses
for the same reason. The window shows footer messages and
the swap outcome for 2 s (`SpawnerWindow.MessageMilliseconds`), longer only while a release is pending; the
harness still reads `status` after that. Both of the mod's windows pass `NoScrollbar | NoScrollWithMouse`, as KSA's
own console windows do: `ConsoleStyle.FooterWarning` lays a footer-high `Dummy` from below the footer's padding,
which overflows the window and gave it a second scrollbar.

First run (2026-12-10, KSA 2026.11.25.5949): 26 of 26; cabin-view 123 of 123. With the one spawn point and the
fanned push: 16 of 16 released in three runs out of three (a random push had let 8 of 16 through in one run);
sardines 80 of 80 and indicators 194 of 194 twice.
