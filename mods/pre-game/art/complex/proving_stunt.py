"""Mirrored, 6 m wide concrete stunt lanes through the two perimeter openings."""
from kit import layout as lay

AXIS = -350.5
WIDTH = 6.0
OPENING = 24.0  # 6 m ramp and 9 m driving clearance on either side
BASE = lay.TERRAIN + .062  # clear the tessellated terrain by a few centimetres
SIDES = {'West': (-454.0, -432.0, 1), 'East': (-146.0, -168.0, -1)}


def top(t):
    """Horizontal tangent at the run-up, rising 2 m with a 1:3 tangent at the lip."""
    return BASE + 2.0 * (t / 12.0) ** 2


def build(M):
    a, b = AXIS - WIDTH / 2, AXIS + WIDTH / 2
    for name, (start, foot, direction) in SIDES.items():
        x0, x1 = sorted((start, foot))
        # Each level runway is a single box, with a short apron at its outer edge easing up from the terrain.
        # The main ramp has a continuous closed mesh and twelve matching convex wedges.
        bottom = lay.TERRAIN - .35
        entry = [(start - direction, lay.TERRAIN + .004), (start, BASE), (foot, BASE)]
        runway = [[(x, a, bottom), (x, b, bottom), (x, b, z), (x, a, z)] for x, z in entry]
        with M.piece(f'Stunt{name}Runup', 'CastConcrete', distance=650) as s:
            s.rings(runway if direction > 0 else runway[::-1])
        M.collider_hull(runway[0] + runway[1], building='proving')
        M.collider_box(((x0 + x1) / 2, AXIS, (BASE + bottom) / 2), (x1 - x0, WIDTH, BASE - bottom), building='proving')
        # One shared cross-section per metre avoids internal faces or height seams in the render mesh.
        stations = [(foot + direction * t, top(t)) for t in range(13)]
        loops = [[(x, a, bottom), (x, b, bottom), (x, b, z), (x, a, z)] for x, z in stations]
        if direction < 0:
            loops.reverse()
        with M.piece(f'Stunt{name}Ramp', 'CastConcrete', distance=650) as s:
            s.rings(loops)
        for first, second in zip(loops, loops[1:]):
            M.collider_hull(first + second, building='proving')
