#!/usr/bin/env python3
"""The CustomMass of assets/TheDish.xml: centre of mass and inertia per kilogram of 20 t spread over the real shape,
and the same for the 2 m part: lengths times its scale, inertia per kilogram times the scale squared.

The weights are made up (the real telescope is a thousand tonnes before its tower), the places are not. Each piece is a
body of revolution about part +X at the zenith pose: (tonnes, centre height, mean squared radius, mean squared height
about its own centre). Run it after changing a piece and copy the numbers into the XML (docs/part.md).

The full-size part's tank fills the tower. The game adds the tank's walls to the part's mass by itself, so they come out
of the tower's share here: the empty part weighs 20 t with them. 20 t is what lets it reach orbit on that tank
alone with a margin a person can fly (docs/part.md).
"""
import math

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

TOTAL = 20.0  # tonnes; the shares above add up to 30
PIECES = {k: (w * TOTAL / 30, *rest) for k, (w, *rest) in PIECES.items()}

# The <ConicalTank>: foot and top height, the outer radii the tower has room for there, dome height over radius, wall.
TANK_X, TANK_R, DOME, WALL = (0.15, 10.6), (5.95, 5.65), 0.025, 0.002
# Core's tanks are written down at twice the radius they are drawn with ("true geometric radius" in its XML), so they
# hold four times their shape. So does this one: what a stock tank of its size would.
AS_STOCK = 2
ALUMINIUM = 2793.0                              # Aluminum.2014, kg/m3
HYDROLOX = 1427940.5 / 4334.0                   # kg/m3 in the mix the stock LR91 take, as the game filled it


def solid(x0, length, radius_at, sign=1, n=4000):
    """Volume and its first and second moments, along and across the axis, of a body of revolution."""
    out = [0.0] * 4
    for i in range(n):
        x = (i + 0.5) / n * length
        slab = sign * math.pi * radius_at(x) ** 2 * length / n
        for k, v in enumerate((1, x0 + x, radius_at(x) ** 2 / 2, (x0 + x) ** 2)):
            out[k] += slab * v
    return out


def dome(x0, up, height, radius, sign=1):
    """Half an ellipsoid on x0, crown up or down."""
    shape = lambda x: radius * math.sqrt(max(0.0, 1 - (x / height) ** 2))
    return solid(x0, height, shape, sign) if up else solid(x0 - height, height, lambda x: shape(height - x), sign)


def tank():
    """What KSA.TankGeometry.ComputeConicalTank makes of it: the volume, and the walls as a piece."""
    r0, r1 = (AS_STOCK * r for r in TANK_R)
    h0, h1 = DOME * r0, DOME * r1
    foot, top = TANK_X[0] + h0, TANK_X[1] - h1
    side = lambda inset: lambda x: r0 + (r1 - r0) * x / (top - foot) - inset
    inside = [solid(foot, top - foot, side(WALL)), dome(foot, False, h0 - WALL, r0 - WALL), dome(top, True, h1 - WALL, r1 - WALL)]
    walls = [solid(foot, top - foot, side(0.0)), solid(foot, top - foot, side(WALL), -1)]
    for at, up, h, r in ((foot, False, h0, r0), (top, True, h1, r1)):
        # The game scales a dome's wall so that the area (Thomsen's formula) times the wall comes out.
        area = 2 * math.pi * ((r ** 3.215 + 2 * (r * h) ** 1.6075) / 3) ** 0.622084
        wall = WALL * area / (2 * math.pi / 3 * (r * r + 2 * r * h))
        walls += [dome(at, up, h, r), dome(at, up, h - wall, r - wall, -1)]
    volume, along, across, squared = (sum(w[k] for w in walls) for k in range(4))
    at = along / volume
    return sum(i[0] for i in inside), (volume * ALUMINIUM / 1000, at, across / volume, squared / volume - at * at)


total = sum(p[0] for p in PIECES.values())
center = sum(p[0] * p[1] for p in PIECES.values()) / total
ixx = sum(m * r2 for m, _, r2, _ in PIECES.values()) / total
iyy = sum(m * (r2 / 2 + h2 + (x - center) ** 2) for m, x, r2, h2 in PIECES.values()) / total
print(f'mass {total * 1000:.0f} kg, X {center:.1f}, Ixx {ixx:.0f}, Iyy = Izz {iyy:.0f}')
print(f'2 m part: X {center * SMALL:.3f}, Ixx {ixx * SMALL ** 2:.3f}, Iyy = Izz {iyy * SMALL ** 2:.3f}')
volume, walls = tank()
mass, at, r2, h2 = walls
rest = total - mass
place = (total * center - mass * at) / rest
axial = (total * ixx - mass * r2) / rest
lateral = (total * iyy - mass * (r2 / 2 + h2 + (at - center) ** 2)) / rest - (place - center) ** 2
print(f'tank {volume:.0f} m3, {volume * HYDROLOX / 1000:.0f} t of hydrolox, walls {mass * 1000:.0f} kg at X {at:.3f}')
print(f'CustomMass of the full-size part without them: {rest * 1000:.0f} kg, X {place:.2f}, Ixx {axial:.0f}, '
      f'Iyy = Izz {lateral:.0f}')
