#!/usr/bin/env python3
"""The CustomMass of assets/TheDish.xml: centre of mass and inertia per kilogram of 30 t spread over the real shape,
and the same for the 2 m part: lengths times its scale, inertia per kilogram times the scale squared.

The weights are made up (the real telescope is a thousand tonnes before its tower), the places are not. Each piece is a
body of revolution about part +X at the zenith pose: (tonnes, centre height, mean squared radius, mean squared height
about its own centre). Run it after changing a piece and copy the numbers into the XML (docs/part.md).
"""
AXIS = 21.4                 # elevation axis above the ground
VERTEX = AXIS + 6.0         # the dish's lowest point
R, F = 32.0, 26.2           # dish radius and focal length
SMALL = 0.03093             # the 2 m part's size: 2 m over the model's widest point, 64.66 m

DEPTH = R * R / (4 * F)
PIECES = {
    "tower": (13.0, 10.7 / 2, 6.6 ** 2 * 0.75, 10.7 ** 2 / 12),
    "turret": (5.0, 14.5, 5.0 ** 2 / 2, 7.0 ** 2 / 12),
    "hub": (4.0, 19.0, 4.0 ** 2 / 2, 8.0 ** 2 / 12),
    # A sheet with the same weight on every square metre of aperture: mean height half the depth.
    "dish": (7.0, VERTEX + DEPTH / 2 - 1.5, R * R / 2, DEPTH ** 2 / 12 + 1.0),
    "cabin": (1.0, VERTEX + 25.0, 5.0 ** 2 / 2, 8.0 ** 2 / 12),
}

total = sum(p[0] for p in PIECES.values())
center = sum(p[0] * p[1] for p in PIECES.values()) / total
ixx = sum(m * r2 for m, _, r2, _ in PIECES.values()) / total
iyy = sum(m * (r2 / 2 + h2 + (x - center) ** 2) for m, x, r2, h2 in PIECES.values()) / total
print(f'mass {total * 1000:.0f} kg, X {center:.1f}, Ixx {ixx:.0f}, Iyy = Izz {iyy:.0f}')
print(f'2 m part: X {center * SMALL:.3f}, Ixx {ixx * SMALL ** 2:.3f}, Iyy = Izz {iyy * SMALL ** 2:.3f}')
