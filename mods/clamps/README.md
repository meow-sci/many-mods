# Clamps

Hold a rocket steady while its engines come up to thrust. The last attached clamp keeps the rocket fixed, even with uneven engine bells, an offset load or a single support.

![Four hold-down clamps supporting a rocket above the pad](docs/media/screen4.webp)

## Using the part

1. Install StarMap 0.5.4 and enable **clamps** alongside Core. Open **Coupling** and surface-mount **Hold-down Clamp** on a tank. Radial symmetry works. Grab the red head to reposition a clamp. For individual mounts, use 1× on a part outside a symmetry group. KSA can mirror attachments on paired boosters even at 1×.
2. Right-click a head in the editor or on the pad. **Height above pad** sets the gap below the lowest vehicle geometry, from 1 to 50 m, initially 2 m. The largest request sets the height of the whole assembly. For example, clamps set to 2, 3 and 6 m keep their individual settings and hold the rocket 6 m above the pad. Each tower spans the distance from its own mount to the pad. Releasing the 6 m clamp alone leaves the rocket at that height. **Horizontal offset** adds 0 to 50 m to just that tower's automatic reach, initially 0 m. The sliders use metres. A paused flight applies height changes when physics resumes.
3. Put engine activation in sequence 1 and clamp releases in sequence 2. Start the engines and set throttle using the normal flight controls. KSA can also release groups separately. Keep the decoupler enabled on each clamp you plan to stage.
4. Fire the release sequence. Each tower swings away on its foot pin with the arm at full length. The foot stays bolted to the pad, and the truss settles onto a 45° bumper. The rocket stays put until the last clamp releases, then lifts or drops according to thrust.

![Two towers on their stops while the shorter pair holds the rocket with its engines firing](docs/media/screen5.webp)

Released towers are scenery. They follow simulation time and survive a game save. Launching another vehicle at the same site clears the old towers. A launch at a different site leaves them in place.

Both settings travel with each copy in native vehicle and game saves. Keep the mod enabled when loading those designs. See the [implementation and limits](docs/overview.md) and [test scenarios](docs/game-tests.md).
