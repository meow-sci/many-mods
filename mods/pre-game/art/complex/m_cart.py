"""Module cart (block-out): the golf cart prop drawn in the bays (parked carts are props until a kitten comes close;
the drivable cart is a rovers-system vehicle built from the same look). Local frame: origin on the ground under the
cart's centre, front facing +x. Two seats, roof on four posts, four wheels."""
from kit import Module

M = Module('cart', zone='grounds')
with M.prop('Cart', 'Cart', distance=120) as s:
    s.box((-1.15, -.6, .3), (1.15, .6, .75))              # body
    s.box((.6, -.6, .75), (1.15, .6, 1.0))                # bonnet
    s.box((-.55, -.55, .75), (.15, .55, .95))             # seat
    s.box((-.6, -.55, .95), (-.45, .55, 1.35))            # back rest
    for x in (-1.0, 1.0):
        for y in (-.55, .55):
            s.box((x - .03, y - .03, .75), (x + .03, y + .03, 1.75))
    s.box((-1.1, -.62, 1.75), (1.1, .62, 1.8))            # roof
    for x in (-.8, .8):
        for y in (-.6, .6):
            s.cylinder((x, y - .1, .3), (x, y + .1, .3), .3, 12)
