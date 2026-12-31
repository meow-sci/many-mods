---
type: Known Issues
description: Scope of the contact approximation and checks needed for a new game build.
---

# Limits and follow-up

* **Surface marks.** Marks use visible terrain depth and never move collision geometry. A drop on a platform, a static prop or water should leave no soil mark. Very large steps, terrain LOD differences and abrupt turns can leave gaps. Check `marks.state` for dropped contacts and compare the sampled point to scene depth before changing projection thickness. Only contacts on a full part with an OutOfOptionsWheel component are reserved for tires. A wheel and hull implemented as subparts of one such part share the exclusion. Other wheel systems need a matching component rule. Test new packs with the inverted rover scenario.

* **Narrow edges and moving decks.** The pad samples a central point and eight rim points on KSA static ground, terrain blocks and static clutter. A thin ridge between samples or a deck on a moving vessel can reach the native rigid collision path. Try a pad straddling a thin edge. A future extension could sweep the actual pad shapes and exchange equal impulses with dynamic decks.
* **Unloaded legs.** Travel follows the supporting surface. There is no separate unsprung mass or free-flight extension time. A leg losing contact returns to full length. For a slow-motion extension test, film liftoff after loading one side and compare against a finite piston mass model.
* **Sleep limits.** The [warp test](game-tests.md) covers a lander on four pads on lunar terrain. Fewer than three loaded terrain pads, or a hull resting on a native contact, leave sleep to KSA. To investigate slow warp there, compare `vehicle.info.onRails` and `legs.state` step counts. Check constraint ownership before relaxing the guard. A sleeping vessel keeps its last compression in memory. Check loaded saves separately since compression is not reconstructed on rails. Changing settings wakes only the controlled lander.
* **Next build.** The announced stock crash setting is unavailable in the pinned snapshot. Inspect the new XML, animation and contact-load semantics and rerun the scenarios. Check for native springs before allowing two solvers to act on one foot.
