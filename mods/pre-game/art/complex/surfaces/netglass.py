"""Complex_NetGlass: one triangular pane of the bubbles' glazing with its bars (art.md "Materials", materials.NET_UV).

    python surfaces/netglass.py [--size 2048]

Every pane maps its corners onto materials.NET_UV in any order, so the picture is the same from each corner and edge:
each pixel's barycentric coordinates in the UV triangle place it on an equilateral pane of NET_SIDE metres, and everything
is drawn in those metres. Half a bar (light grey painted aluminium, 0.07 m wide, rounded in the normal map) along each
edge with a black silicone gasket line; in each corner a sixth of the steel node star (a disc and six tapered arms with a
bolt cap); the glass inside: faint green-grey tint, alpha 0.10 with smudges and a little dust toward the frame. Outside
the triangle the texture is bar, so mips and the pane's thin edge faces (materials.NET_BAR_UV) read as bar.
"""
import argparse
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import common as C  # noqa: E402
from common import materials  # noqa: E402

BAR = .035          # half the bar width, m
GASKET = .006       # black silicone beyond the bar, m
STAR = .095         # node disc radius, m
ARM = (.06, .30)    # star arm half-width at the node, arm length (m)
BOLT = .03


def make(size):
    S = materials.NET_SIDE
    u, v = C.grid(size)
    (ax, ay), (bx, by), (cx, cy) = materials.NET_UV
    det = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    l0 = ((by - cy) * (u - cx) + (cx - bx) * (v - cy)) / det
    l1 = ((cy - ay) * (u - cx) + (ax - cx) * (v - cy)) / det
    lam = np.stack([l0, l1, 1 - l0 - l1], -1)
    E = np.array([(0, 0), (S, 0), (S / 2, S * 3 ** .5 / 2)], np.float32)
    P = lam @ E                                        # metres on the equilateral pane
    h = S * 3 ** .5 / 2
    d_edge = lam.min(-1) * h                           # distance to the nearest edge (negative outside)
    px = S / size                                      # about a texel in metres
    corner_d = np.stack([np.hypot(P[..., 0] - E[k, 0], P[..., 1] - E[k, 1]) for k in range(3)], -1)
    dc = corner_d.min(-1)

    # Star: a disc plus tapered arms along the six bars of a node (two of them along this pane's edges, plus the bisector
    # direction counts as a seam between panes: arms follow the edges only).
    arm = np.zeros_like(dc)
    for k in range(3):
        for j in range(3):
            if j == k:
                continue
            d = E[j] - E[k]
            d = d / np.linalg.norm(d)
            rel = P - E[k]
            along = rel @ d
            across = np.abs(rel[..., 0] * d[1] - rel[..., 1] * d[0])
            w = ARM[0] * np.clip(1 - along / ARM[1], 0, 1)
            arm = np.maximum(arm, C.smooth(px, -px, across - w) * (along > 0))
    star = np.maximum(C.smooth(px, -px, dc - STAR), arm)
    bar = C.smooth(px, -px, d_edge - BAR)
    gasket = C.smooth(px, -px, d_edge - BAR - GASKET) * (1 - bar)
    frame = np.maximum(bar, star)
    bolt = C.smooth(px, -px, dc - BOLT)

    # Height: rounded bar, flat star plate with a chamfer, domed bolt.
    t = np.clip(d_edge / BAR, 0, 1)
    hb = .012 * np.sqrt(np.clip(1 - t * t, 0, 1)) * bar
    hs = .010 * C.smooth(0, .012, np.minimum(STAR - dc, 1)) * star
    hbolt = .008 * np.sqrt(np.clip(1 - (dc / BOLT) ** 2, 0, 1))
    height = np.maximum(hb, hs) + hbolt

    # Glass: smudges (fbm), a dust film toward the frame, a rare drip line.
    smudge = C.fbm(u, v, 6, 5, seed=3)
    blot = C.smooth(.55, .8, C.fbm(u, v, 3, 4, seed=8))
    dust = np.exp(-np.maximum(d_edge - BAR, 0) / .12)

    glass_col = C.hexc('#a9c3c4')
    bar_col = C.hexc('#c4c7c8')
    star_col = C.hexc('#a6aaad')
    col = np.broadcast_to(glass_col, P.shape[:2] + (3,)).astype(np.float32)
    col = C.mix(col, '#8f9890', dust * .5)
    col = C.mix(col, '#1c1d1e', gasket)
    barc = C.mix(np.broadcast_to(bar_col, col.shape).astype(np.float32), '#b4b7b8', C.fbm(u, v, 24, 3, seed=5) * .6)
    col = C.lerp(col, barc, bar)
    col = C.lerp(col, np.broadcast_to(star_col, col.shape).astype(np.float32), star)
    col = C.mix(col, '#8b8f92', bolt)

    alpha = .10 + .06 * smudge + .08 * blot * smudge + .10 * dust
    alpha = np.maximum(alpha, gasket)
    alpha = np.maximum(alpha, frame)

    ao = 1 - .25 * np.exp(-np.maximum(d_edge - BAR, 0) / .01) * (1 - frame)
    ao = np.where(frame > .5, 1 - .15 * C.smooth(STAR + .02, STAR - .01, dc) * (1 - star) * bar, ao)
    rough = .04 + .10 * dust + .08 * blot
    rough = C.lerp(rough, .45 + .1 * C.fbm(u, v, 30, 3, seed=11), bar)
    rough = C.lerp(rough, .35, star)
    rough = C.lerp(rough, .7, gasket)
    metal = .7 * star * (1 - bar * (1 - star)) + .1 * bar
    normal = C.normal_from_height(height, px, wrap=False)
    return dict(Diffuse=col, Normal=normal, ORM=C.orm(ao, rough, metal), Alpha=alpha)


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--size', type=int, default=materials.TABLE['NetGlass'][1])
    a = a.parse_args()
    C.install('NetGlass', make(a.size))


if __name__ == '__main__':
    main()
