---
type: Design
title: How the landing legs absorb energy
description: Real lander designs, assumptions, independent foot contact, load limits and deployment.
---

# Choosing an absorber

[NASA's Apollo 11 touchdown reconstruction, figure 5 and table 3](https://ntrs.nasa.gov/api/citations/20260000331/downloads/Apollo%2011%20LM%20Touchdown%20Dynamics%20VnV%20for%20HLS.pdf) describes a telescoping primary strut with 0.812 m of available crush stroke. Stacked aluminum honeycomb sections absorb energy at successive load levels. Crushed material stays crushed. [DLR's CALLISTO design, section 3.3](https://elib.dlr.de/129444/1/EUCASS_FP0262_1906190838.pdf) also places a replaceable honeycomb absorber above the pad. Its pneumatic deployment system serves a different purpose. Single-foot and two-foot leading impacts are critical cases.

For repeat landings and changes of static load we want recoverable travel. [EUCASS 2019-183](https://www.eucass.eu/component/docindexer/?id=5955&task=download) models a launch vehicle strut with gas storage and controlled oil flow. At 3 m/s the authors report a simulated 0.203 m stroke for their 25,000 kg case. [A reusable lander study with drop testing](https://www.sciencedirect.com/science/article/pii/S1000936121002557) also considers the geometry and absorber together. [This review, equations 4–6](https://www.mdpi.com/2071-1050/13/16/9147) describes gas compression and orifice damping. These motivate the law below. The published vehicles have different geometry and loads. Chamber pressure cannot be used as a part failure stress.

# Force and strength

In `src/Physics/Shock.cs`, shortening speed v is positive. For stock scale and stroke x in [0,L],

```text
gas = G ((1 - f x/L)^(-n) - 1)
oil = clamp(c v + b v |v|, -relief, relief)
strut force = max(0, springFactor * gas + valveFactor * oil)
```

At 100% both factors equal one. Spring ranges from 10% to 200%. The selected compression or rebound factor ranges from 0% to 200% and includes the relief contribution. Damping caps both valves. The vessel masters cap all four leg settings independently. The compression factor is the smallest of the leg's effective damping, master compression and any leg compression override. Rebound uses the same rule for its own direction. For example, 90% vessel damping, 70% master compression and 80% leg damping give that leg 70% compression and 80% rebound with the other controls linked. Changing a spring changes support at rest. A damper only acts while the piston moves.

Subtracting the reference pressure gives zero force at full extension. The linear low-speed coefficient c switches between 12 and 32 kN·s/m on compression and return. The quadratic term is 4.3 kN at 1 m/s. A 95 kN bypass limit caps the oil contribution. Gas force keeps rising. Default L is 0.55 m, G is 26 kN, f is 0.8, n is 1.3. Geometrically similar legs scale stroke by length and forces by area.

A 15.7 t lander descending at 3 m/s has about 71 kJ of translational energy before gravity does further work. Four equally loaded feet would each need about 18 kJ, or 32 kN average over the available stroke before accounting for leg angle. The solver never divides by four. The per-leg reactions follow the current contact geometry, mass and inertia.

The equivalent load section defaults to 40 cm² (roughly the annulus of a 193 mm tube with a 6.8 mm wall). This is an adjustable game assumption, not a measured stock wall thickness or a spacecraft material rating. At 65 MPa this gives 260 kN. The resultant impulse divided by step time and section area gives stress. Report it as a peak through the game's 10 ms reference interval, taking the maximum with native impact load so a stationary vessel does not accumulate repeated damage. KSA retains the failure and debris decisions. Bottoming, tipping or hitting the chassis can still cause a native failure.

# Contact and rendering

1. At full deployment capture the stock animation's absolute foot and piston poses. Retraction unregisters the leg. Use piston local +X as the axis into the bore. The socket already rotates independently in the stock animation.
2. Request KSA contact steps near the ground. In the simulation frame sample the ball tip and eight points around the 0.2611 m disc along the piston axis. Query Bepu once with a swept box containing the whole pad. A 0.29 m margin at unit scale encloses both the ball and the rim points. Filter each candidate with KSA's ground predicate, then ray-test its shape at all nine points. Retain the deepest eligible hit and its normal. Native child colliders stop the piston at full travel while close to support. Refit the compound bounds when they move.
3. Use point velocity v + ω × r at the contact arm from the current centre of mass. The axial rate is the closing normal speed divided by the projection of the axis onto the normal. Solve the implicit force over the remaining step, including upcoming gravity, thrust and torque. Up to ten alternating passes couple the legs through the same six-degree-of-freedom body. Stop if no impulse changed in an entire pass. Compute the normal lever and effective mass once per contact for that step. Friction resists pad slip including piston motion and is limited by the normal reaction.
4. Return only the velocity increments to Bepu. Record contact and load after KSA clears and fills its own contact pass. On the main thread slide the two existing meshes together by measured stroke from their absolute rest positions. The mount and bore stay fixed.

The rover mod provided examples of step timing, contact reporting and safe rendering. This mod has its own contact model, settings and solver. See [limits](known-issues.md).

# Settling and time warp

KSA 6121's `ConstraintSim.ReadBackFromSim` and `UpdateVehicleFromSim` look for a sleeping body with at least one native constraint. A suspended lander can have none. The pistons keep the rigid stops above the ground and support comes from impulses. Reporting terrain contact alone leaves the craft in full physics even when surface speed reads zero.

After integration, each vessel counts continuous simulation time with at least three compressed legs carrying load on terrain, linear speed below 2 mm/s and angular speed below 0.001 rad/s. Measuring after the step includes gravity. Gaps, thrust or actuator commands, moving part animations, any native constraint, invalid motion or leaving the rotating surface frame reset the timer. A native constraint could connect another body that would sleep with the lander.

After one second, `Rig.Report` sleeps the Bepu body before readback, zeros surface motion and sets terrain contact, motionless time and the rails flag together. The last travel and load readings remain visible. KSA handles normal wake events including thrust. Settings and trim changes wake the controlled craft so it can find its new equilibrium. The mod never changes the clock speed.

# Reading tilt

Use the outward radial unit vector in the vessel frame. The nose is +X. Project down onto the map with +Y forward and −Z right. The low side has components (up.Z, −up.Y) in right and forward order. Scale that direction by the angle between the nose and the radial vector. This keeps diagonal tilt consistent with the reported total. The bubble shows attitude relative to local vertical independently of the terrain normal. It cannot predict whether a pad will slip.

# Implicit solve

For a remaining contact interval h, free closing speed u, compliance a and impulse j, evaluate the residual `j - h F(x + h (u - a j), u - a j)`. The force law increases monotonically with closing speed, so the residual increases at least as fast as j. Its absolute value bounds the impulse error. Reuse a previous pass's impulse only when it passes that test. Otherwise try bracketed secant steps, with bisection as a fallback across valve and travel limits. The tolerance is the larger of 0.0005 N·s and half the final bin of the original 14 bisections. No forces or terrain hits are reused across physics steps.
