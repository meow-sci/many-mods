"""Module cart. The fleet consists of rover vehicles built from the parts below. The bays show complete
parked props when the fleet is unavailable. See cart_model.py for geometry and cart_parts.md for the pivots.

The parked props and drivable bodies share each livery. The existing Cart, CartBlue and CartOrange prop
names remain tied to their slots. The wheel, axle and moving suspension parts use the same custom Cart atlas."""
from mathutils import Vector

import cart_model as C
from cart_liveries import draw_atlas
from kit import Module, layout

# Draw the shared UV sheet before kit builds the preview material. No smart re-packing or Cycles bake.
draw_atlas(layout.OOO_ROVERS_TEXTURES)

M = Module('cart', zone='grounds')
for parked, frame, livery in (('Cart', 'CartBody', 'polaris'), ('CartBlue', 'CartBodyBlue', 'hunter'),
                              ('CartOrange', 'CartBodyPink', 'banjo')):
    with M.prop(parked, 'Cart', distance=250) as s:
        s.pivot = Vector((0, 0, -C.PARKED_LIFT))
        C.cart(s, livery)
    with M.prop(frame, 'Cart') as s:
        C.body(s, livery)
with M.prop('CartWheel', 'Cart') as s:
    C.wheel(s, (0, 0, 0))
with M.prop('CartAxle', 'Cart') as s:
    s.pivot = Vector(C.AXLE)
    C.axle(s)
for name, pivot in C.CORNER_PIVOTS.items():
    with M.prop(name, 'Cart') as s:
        s.pivot = Vector(pivot)
        C.running_gear(s, name)
