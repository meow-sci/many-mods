---
type: Guide
description: Fly the Enterprise from Earth using the two selectable helms, lift bank and concealed drive.
---
# Flying the Enterprise

[Install Trek Wars](../README.md#load-the-enterprise) and select **USS_Enterprise_NCC_1701** in **Launch Existing Vehicle**. The mod updates the Enterprise template at startup. Give any custom variant its own name and folder before restarting KSA.

## Earth launch

These cues are for Earth at **GSC ELA-4**. Use the default east-facing placement, with the bridge above the saucer. This is a remote-controlled ship. Use a ground station with a clear link and check control authority before launch. The deflector carries an S/X-band radio. Earth can block the link later in orbit. An uncrewed ship needs relays for continuous coverage under normal signal rules.

1. **Lift.** Use the default vertical helm, RCS enabled, strict attitude control, roll decoupled and the flight computer tracking **Up**. Activate sequence 1 and start the main engines at full throttle. Seven short blue-white jets should appear, four beneath the engineering hull and three under the saucer. Watch predicted apoapsis.
2. **Cut off** near **355–360 km apoapsis**. The ship should be about 93 km above Earth and still climbing quickly. Shut down the engines. Right-click the sensor dome in the center of the saucer's underside and clear **Active** for the VTOL lift bank.
3. **Change helms.** Activate sequence 2 with the main engines off. Right-click the bridge dome on top of the saucer and select **Control From Here**. Select **Ahead** in the local horizontal frame (LVLH), with **Roll Up**. Confirm the bow points along the horizon, the deck is upright and only the nacelle drive is active. Let the ship coast.
4. **Insert.** Start the forward drive at full throttle as upward speed falls through approximately **945 m/s** around 310 km altitude. Keep tracking Ahead throughout. Watch the actual orbit and return to 1× near 7.4 km/s inertial speed. Shut down near **7.69 km/s inertial** when the periapsis is well above the atmosphere and close to the apoapsis. At full power one second adds about 45 m/s. Use small throttle settings for final adjustments.
5. **Steer.** Leave the bridge helm selected and use 1× for turns. Switch to **Prograde** or **Retrograde** for orbital maneuvers. Wait for attitude lock before applying thrust. The RCS jets are invisible. Watch the navball and angular rates. The orange collectors stay lit independently of throttle.

KSA adds active engines when staging. **Sequence 2 alone leaves lift enabled.** The manual handoff preserves the lift bank for later use. Running both banks produces diagonal thrust and can exceed the load limit. If the deck rolls during the switch, cut power and check the bridge helm, Ahead and Roll Up before resuming.

## Using lift again

With the engines shut down, clear **Active** at the bridge. Select the underside sensor dome, set **Control From Here** there, enable its lift bank, and track Up with roll decoupled. Near Earth's surface the starting hover estimate is 25–26% throttle. Adjust against actual vertical speed. An invisible 24 × 46 m landing contact steadies the rounded keel on the pad. Use level ground and aim for less than 1 m/s at touchdown. Radar altitude refers to the center of mass. Note the reading before takeoff, about 47 m at GSC ELA-4, and use that as your touchdown reference.

## How the ship stays balanced

The two nacelles share one invisible thrust source at the assembled center of mass. The bridge helm's local forward axis follows that drive. All three hydrogen supplies sit at the same center so fuel burn preserves alignment. Each bank has an independent reservoir. Four engineering jets balance the longer lever arms of the two saucer side jets and the single bow jet. A saucer jet has about 61% of the thrust of an engineering jet. The seven outlets share one controller and the same total throat area as the earlier four. Six opposed pairs handle rotation and six centerline jets handle translation. KSA derives the RCS mappings from jet positions and directions when the helm changes.

The powered parts use a fictional thermal reaction and native nozzles. Full lift produces about 7.33 GN and the forward drive about 8.61 GN at a launch mass of 190,832 tonnes. The drive favors endurance at high acceleration. At the tested load, full forward power stays below the stock 5 g limit. The test software is excluded from the mod package.
