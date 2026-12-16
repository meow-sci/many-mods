# Golf cart: meshes for the drivable cart

The parked carts are props (`Cart`, `CartBlue`, `CartOrange`, each with `CartScreen`). The drivable cart (plan Task 11, a
rovers-system vehicle) is built from the part meshes below. All are in `assets/Meshes/Complex/Cart.glb` as static objects
`PreGameComplex_Prop_<Name>` (`assets/PreGameComplex_Cart.xml`), drawn with material `PreGameComplex_Cart` (baked atlas
`Complex_Cart_*`, from `art/complex/cart_model.py` through `bake.py`), the windscreen with `PreGameComplex_Glass`.

Frames as modelled (Blender, site axes): metres, **x forward, y left, z up**. The exporter writes every prop in the asset
frame **+X up, +Y forward, +Z left** (site (x, y, z) to asset (z, x, y)). Rover parts (`docs/rovers/parts.md`) use +X up,
+Z forward: turn these meshes 90 degrees about +X (asset +Y forward to +Z forward) when making game parts of them.

| Mesh | Origin | Axes and moving joint | Size | Triangles |
|---|---|---|---|---|
| `CartBody` | on the ground under the middle of the cart, halfway between the axles | fixed; front +x | 1.80 m nose to footrest (x -1.04 to 0.84), 1.10 m wide over the fender trims, roof top 1.39 m | 1 220 |
| `CartWheel` | the hub centre | spins about **+y** (the axle) through the origin; symmetric, so it looks right turned by 180 degrees | diameter 0.36 m, width 0.14 m | 336 |
| `CartAxle` | the middle of the rear axle | fixed to the body (or a suspension sub-part); the rear transaxle with differential, motor housing (ahead of the axle, left) and the two leaf springs | 0.72 m between the axle ends | 124 |
| `CartScreen` | as `CartBody` | fixed, acrylic windscreen between the front struts (Glass, blended) | 0.9 x 0.55 m | 12 |

Where the wheels and the axle go on the body (body frame):

| What | x | y | z |
|---|---|---|---|
| front wheels (hubs) | 0.56 | +-0.43 | 0.18 |
| rear wheels (hubs) and `CartAxle` origin | -0.58 | +-0.43 (axle 0) | 0.18 |
| driver's seat (left), passenger (right), eye height seated | -0.38 | +0.22, -0.22 | about 1.1 |
| rear-facing bench, two kittens facing -x | -0.85 | +-0.22 | seat top 0.63 |
| steering wheel centre (the column leans back 22 degrees from vertical toward -x) | 0.25 | 0.22 | 0.845 |
| headlamps (glow after dusk: surface LampLens) | 0.79 | +-0.27 | 0.47 |

Ground clearance under the frame rails 0.15 m; floor at 0.255 m. The front axle and its leaf springs are part of
`CartBody` (the front wheels steer about vertical axes through the front hubs). The parked props hold body, axle and four
wheels in one mesh (2 688 triangles) and need no collider of their own (a parked cart turns into a vehicle when a kitten
boards it).
