# Golf cart meshes and pivots

The three carts use the same lifted single-seat chassis and running gear. Hunter uses powder blue and orange, Polaris
uses pearl white with navy, light blue and red, and Banjo uses muted pink and burgundy. The driver name is on the left.
`cart_model.py` builds the shared geometry and `cart_liveries.py` supplies the paint. The ready craft folders are
`GolfCartBlue` (Hunter), `GolfCart` (Polaris) and `GolfCartPink` (Banjo).

`m_cart.py` authors the parked props and drivable parts. The exporter writes the body, axle and parked prop meshes to `assets/Meshes/Complex/Cart.glb` as
`PreGameComplex_Prop_<Name>`. The six moving gear meshes are exported to OutOfOptions as `OutOfOptions_Rover_CartGear.glb`, with names `OutOfOptions_Rover_CartGear_*`. All use OutOfOptions’ shared `OutOfOptions_Rover_Cart` atlas. The PNG masters and encoded textures live in OutOfOptions. Parked prop meshes are the fallback when the
fleet cannot be created. In normal play the fleet is spawned as real landed vehicles and its bay props are hidden.
`scene-actions.json` assigns Hunter, Polaris and Banjo in that order within each parking area.

The authored frame is in metres with **+X forward, +Y left, +Z up**. The exporter writes **+X up, +Y forward, +Z left**.
The XML turns the part meshes 90 degrees about +X, giving **+X up, +Y right, +Z forward** in the rover part frame.

| Mesh | Model origin and motion |
|---|---|
| `Cart`, `CartBlue`, `CartOrange` | Polaris, Hunter and Banjo parked props. Origin at ground level below the body. |
| `CartBody`, `CartBodyBlue`, `CartBodyPink` | Frame, single bench, dash, open canopy and body paint. Origin under the centre in the original assembly frame. Hardware from front to rear is 1.95 m long and the canopy is 1.17 m wide. |
| `CartWheel` | Hub centre. Spins about the model's Y axis. The 0.60 m diameter by 0.19 m tyre has 40 radial stations, 40 staggered tread blocks and five raised alloy spokes on each face. Parked and drivable tyres share this geometry. |
| `CartAxle` | Rear transaxle centre. The housing stays fixed to the body. |
| `CartArm`, `CartUpright`, `CartSpringUpper`, `CartSpringLower`, `CartCoil` | Each mesh is local to its own pivot, with the right-hand corner as the master. The rover pose system moves the upright, lower arm and coilover endpoints from travel and steering. The left-side corners are turned 180 degrees about the part's up axis. |

The front wheel centres are at (0.56, ±0.4808, 0.18) and the rear centres at (-0.58, ±0.4808, 0.18) in the authored body frame, giving a 961.6 mm track. The hub motor's 70.8 mm axial reach puts each wheel 50.8 mm further out while the knuckle and chassis mount remain in place. The parked props use the same centre positions. The axle
centre is at (-0.58, 0, 0.18). The 0.30 m tyre radius raises the original assembly frame by about 0.12 m above the contact
surface at rest. The parked props carry that lift in their mesh. Rover suspension allows 0.12 m bump and 0.13 m droop.
The driver's seat reference is at (-0.42, 0, 1.08), 0.523 m above the recessed bench cushion. The centre of the pan
is at z = 0.557 and the steering wheel is at (-0.030, 0, 0.843). Both door subparts address the same seat.
The native seated kitten rests its boots on the cushion and holds its paws at its sides.

| Corner mesh key | Model pivot relative to the right-hand corner mount (forward, left, up) |
|---|---|
| `LowerArm` | (0, 0.18, -0.05) |
| `Upright` | (0, -0.05, 0) |
| `SpringUpper`, `Coil` | (0, 0.125, 0.38) |
| `SpringLower` | (0, -0.01, -0.05) |

Each cart body has four stack sockets at (0.18, ±0.36, 0.56) and (0.18, ±0.36, −0.58) in assembly coordinates. The front and rear suspension corners have identical `ChassisMount` plugs and can be swapped independently. Both sockets and plugs follow the right- and left-side mount orientations already used by the templates. The legacy surface `Mount` and `Hub` keep their original indices so previous saved carts load. The old `Screen` subpart slot has no
render component, which preserves the door indices in existing designs and saves. The receiver keeps the driver's
existing seat key. On loading an old world, a former passenger takes the centre seat if it is free. If a driver already
has it, the game returns the passenger to the available roster through its normal crew removal method.

## Rebuild and check

Run the following in `art/complex` with Blender 5.3. The model step draws the three PNG masters, the export
step writes the shared geometry and the texture step builds mipmapped KTX2 files. Save the tracked source from
Blender so its relative texture links follow the change from `out/` to `art/complex/`.

```powershell
./make.ps1 -Module cart -Stage model,export,textures,check
& $env:BLENDER --background --factory-startup out/cart.blend --python-exit-code 1 --python-expr "import bpy, pathlib; bpy.ops.wm.save_as_mainfile(filepath=str(pathlib.Path('cart.blend').resolve()), relative_remap=True, compress=True)"
```

Set `BLENDER` to the executable for the second command. The walk checks use every module's ignored
`out/*.check.json`, even with `-Module cart`. A partial set can report falls on intact paths. Populate all the
caches through the export stage before evaluating those walks. Regenerate the craft with `tools/make-cart-craft.py`
when changing the part assembly. A change to paint or geometry alone leaves craft XML intact.

The site helper's 25 mm silhouette tolerance would collapse a tyre to eight sides. Build the ten profile
rings directly. At 40 stations the deviation from a 300 mm circle stays below 1 mm. Each wheel costs 1,396
triangles and each body 2,480. Including the axle and four moving corners gives 11,036 triangles per live cart.
The parked prop uses simpler static struts and totals 8,868 triangles. Check each prop against `kit.PROPS`.

`cart_liveries.py` draws one 2048-square sheet. Its upper three rows hold the paint, lights and names.
The lower strip supplies the reusable sidewall, tread, upholstery, mat, dash and solid finishes. Place the bonnet
art by crown arc length. Map the tread around the circumference in five repeats and each sidewall radially.
The three bodies and the equivalent parked props reuse their UVs. A generic atlas bake would repack duplicates.

## Fast Blender reviews

With Blender Lab MCP enabled in Blender 5.3, start a separate scratch instance on loopback, for example
`blender --background --online-mode cart.blend --command blender_mcp --host 127.0.0.1 --port 19876`.
Use the extension's Python execution tool in that instance. `kit.build` replaces the current scene. In a fresh
session add the absolute `art/complex` and `art` directories to `sys.path` and run the following for each revision.

```python
import bpy, kit, layout, sys
layout.OOO_ROVERS_TEXTURES = layout.OUT / 'cart-review'
for module in ('m_cart', 'cart_model', 'cart_liveries'):
    sys.modules.pop(module, None)
for material in list(bpy.data.materials):
    if material.name == 'OutOfOptions_Rover_Cart':
        bpy.data.materials.remove(material)
for image in list(bpy.data.images):
    if image.name.startswith('OutOfOptions_Rover_Cart_'):
        bpy.data.images.remove(image)
kit.build('cart')
result = {ob.name: sum(len(f.vertices) - 2 for f in ob.data.polygons) for ob in bpy.data.objects}
```

Isolate `PreGameComplex_Prop_CartBlue`, `PreGameComplex_Prop_Cart` and `PreGameComplex_Prop_CartOrange` for the
fleet preview. Move them along X to 2.41, 0 and -2.41 m. Check a side view from +Y, the front quarter from
(3.4, 8.8, 4.3) and a low front close-up of the springs. In the background MCP context, get the active object
through `bpy.context.view_layer.objects.active`. Stop the scratch instance after review. Verify the fitted seat
and compressed textures in the game's `complex-cart-liveries` shot list.

The six running gear meshes, the body frame and the axle also serve as MeshViews for editor picking and surface attachment. KSA uses those rendered surfaces for face snapping, including the roof and bonnet, and retains the simplified hull boxes for physical collisions. The internal hub motor has no visible mesh.
