"""Module cart: the golf cart drawn in the bays (parked carts are props until a kitten comes close; the drivable cart is a
rovers-system vehicle built from the parts below, art/complex/cart_parts.md). Shapes in cart_model.py.

Props: Cart (white), CartBlue, CartOrange: the whole parked cart in one mesh; CartScreen: its acrylic windscreen (Glass),
placed with every cart. Parts, placed nowhere: CartBody and CartBodyBlue (the drivable carts' bodies), CartWheel (origin at the hub, axle along y), CartAxle (origin on
the rear axle). All on the baked atlas Cart (bake.py), except the windscreen."""
from mathutils import Vector

import cart_model as C
from kit import Module

M = Module('cart', zone='grounds')
for name, paint in (('Cart', 'CartBodyWhite'), ('CartBlue', 'CartBodyBlue'), ('CartOrange', 'CartBodyOrange')):
    with M.prop(name, 'Cart', distance=250) as s:
        C.cart(s, paint)
with M.prop('CartScreen', 'Glass', distance=120) as s:
    C.screen(s)
for name, paint in (('CartBody', 'CartBodyWhite'), ('CartBodyBlue', 'CartBodyBlue')):
    with M.prop(name, 'Cart') as s:
        C.body(s, paint)
with M.prop('CartWheel', 'Cart') as s:
    C.wheel(s, (0, 0, 0))
with M.prop('CartAxle', 'Cart') as s:
    s.pivot = Vector(C.AXLE)
    C.axle(s)
