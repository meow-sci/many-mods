"""The Dish's reflecting surface as a top projection of the 54 m solid disc: u = 0.5 + x/54.8, v = 0.5 + y/54.8.

Follows the 2015 photo taken inside the dish: the 17 m centre of grey-green screwed panels in seven rings, the cream
1970s perforated panels with worn paint along every plank, and the whiter 2003 ring; 30 radial joints inside r 16 m,
60 outside. Writes Reflector_{Diffuse,Normal,ORM} source images (panels only; bake.py adds the rest of the atlas).

    python reflector.py OUT_DIR [SIZE]
"""
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from common import cell_random, fbm, normal_from_height, smooth, srgb_hex, value_noise, write_png

SPAN = 54.8
TAU = 2 * np.pi
CENTRE_RINGS = np.array([0, 1.45, 2.6, 3.8, 5.0, 6.2, 7.35, 8.5])
OUTER_RINGS = np.array([8.5, 12.2, 16.0, 19.2, 22.5, 24.0, 25.5, 27.2])
PLANK = .31            # visible plank pitch of the perforated panels, metres


def build(size):
    axis = ((np.arange(size, dtype=np.float32) + .5) / size - .5) * SPAN
    x, y = np.meshgrid(axis, -axis)
    r = np.sqrt(x * x + y * y)
    theta = np.arctan2(y, x) % TAU
    px = SPAN / size

    centre = r < CENTRE_RINGS[-1]
    sectors = np.where(r < 5.0, 30, np.where(centre, 60, np.where(r < 16, 30, 60)))
    s = theta / TAU * sectors
    sector = np.floor(s).astype(np.int64)
    to_radial = np.abs(s - np.round(s)) / sectors * TAU * r          # metres to the nearest radial joint
    rings = np.concatenate([CENTRE_RINGS, OUTER_RINGS[1:]])
    ring = np.clip(np.searchsorted(rings, r, side='right') - 1, 0, len(rings) - 2)
    to_ring = np.minimum(np.abs(r - rings[ring]), np.abs(rings[ring + 1] - r))
    panel = cell_random(ring, sector, sectors.astype(np.int64), seed=5)
    panel2 = cell_random(ring, sector, sectors.astype(np.int64), seed=11)

    # Noise laid along the planks: long around the dish, short across it.
    around = theta / TAU
    grain = fbm(around * 160, r / .07, 3, 4, period_x=160)
    worn = .55 * fbm(around * 110, r / .09, 21, 4, period_x=110) + .45 * fbm(around * 60, r / .5, 23, 3, period_x=60)
    broad = fbm(x / 5.5 + 40, y / 5.5 + 40, 33, 4)
    mottle = fbm(x / .7 + 90, y / .7 + 90, 47, 4)
    fine = fbm(x / .12 + 400, y / .12 + 400, 51, 2)

    # --- colours (sRGB, from the photos) ---
    grey, cream, white = srgb_hex('#bdbdb5'), srgb_hex('#d3c8b8'), srgb_hex('#d8d5d0')
    tan, bare, dust = srgb_hex('#b3a78f'), srgb_hex('#85878d'), srgb_hex('#c2a27c')
    sealant = srgb_hex('#a99b7c')

    col = np.where(centre[..., None], grey, np.where((r < 22.5)[..., None], cream, white)).astype(np.float32)
    col = col * (1 + (panel - .5)[..., None] * np.where(centre, .05, .07)[..., None])
    peach = (panel2 > .62) & ~centre & (r < 24)
    col = np.where(peach[..., None], col * np.array([1.0, .985, .962], np.float32), col)

    # Planks: a faint line and a faint tone change each.
    plank = r / PLANK
    plank_id = np.floor(plank).astype(np.int64)
    to_plank = np.abs(plank - np.round(plank)) * PLANK
    plank_line = np.where(centre, 0, 1 - smooth(px * .5, px * 1.6, to_plank))
    col *= 1 + (np.where(centre, 0, (cell_random(plank_id, sector, seed=8) - .5) * .045))[..., None]
    col *= (1 - .10 * plank_line * (.4 + .6 * grain))[..., None]

    # Worn paint: patchy per panel, heaviest between r 10 and 18 m, streaked along the planks.
    wear_zone = smooth(8.4, 10, r) * (1 - smooth(16, 23, r))
    wear_amount = np.clip((panel2 - .45) * 1.5, 0, 1) * wear_zone + .10 * (1 - centre) * (broad > .5)
    wear = smooth(.585, .67, worn * .72 + grain * .28 + .17 * wear_amount + .10 * (mottle - .5))
    wear *= np.clip(wear_amount * 1.5, 0, 1)
    col = col * (1 - .42 * wear[..., None]) + tan * (.42 * wear[..., None])

    # Centre panels: peeled to bare metal in a few places and around the hub.
    peel_mask = smooth(.66, .72, mottle * .55 + fine * .25 + broad * .25 + .17 * (1 - smooth(1.2, 2.2, r)))
    peel = peel_mask * centre
    col = col * (1 - .8 * peel[..., None]) + bare * (.8 * peel[..., None])

    # Dust and rain stains: broad, warm, stronger toward the low middle of the dish; drips run inward.
    drip = fbm(around * 900, r / 3.2, 61, 3, period_x=900)
    stain = np.clip(broad * 1.25 - .42, 0, 1) * (1 - smooth(19, 26, r)) * .26
    stain += np.clip(drip - .58, 0, 1) * .55 * np.where(centre, .5, 1) * (1 - .7 * smooth(21.5, 23, r))
    stain += .10 * (1 - smooth(0, .10, to_ring)) + .08 * (1 - smooth(0, .10, to_radial))
    stain = np.clip(stain, 0, .6)[..., None]
    col = col * (1 - stain) + dust * stain
    col *= (1 + (mottle - .5) * .05 + (fine - .5) * .035)[..., None]

    # Joints: a sealed groove, wider where 30 sectors run; ring joints thinner.
    radial_w = np.where(centre, .016, .030)
    radial_line = 1 - smooth(radial_w * .5, radial_w * .5 + px * 1.3, to_radial)
    ring_line = 1 - smooth(.008, .008 + px * 1.3, to_ring)
    zone = 1 - smooth(.02, .02 + px * 1.5, np.abs(r - 8.5))
    joint = np.clip(np.maximum(np.maximum(radial_line, ring_line * .75), zone), 0, 1)
    col = col * (1 - .60 * joint[..., None]) + sealant * .78 * (.60 * joint[..., None])
    halo = np.clip(1 - to_radial / .10, 0, 1) * (~centre) * .05
    col *= (1 + halo)[..., None]

    # Fasteners: clips along the radial joints, a screw grid on the centre panels.
    clip = (np.abs((r / .42) % 1 - .5) < .10) & (to_radial < .035) & ~centre
    in_ring = (r - rings[ring]) / np.maximum(rings[ring + 1] - rings[ring], 1e-3)
    across = np.maximum(np.round(TAU * np.maximum(r, .5) / sectors / .19), 1)
    u = ((s - sector) * across) % 1
    v = (in_ring * 6) % 1
    du = (u - .5) * TAU * r / sectors / across
    dv = (v - .5) * (rings[ring + 1] - rings[ring]) / 6
    screw = (np.hypot(du, dv) < max(.016, px * .75)) & centre & (panel > .25)
    col = np.where((clip | screw)[..., None], col * .62, col)

    # The colours above come from sunlit photos. As a surface colour in the game's sunlight they burn out, so they go in
    # darker and a little greyer.
    tone = col @ np.array([.3, .59, .11], np.float32)
    col = (.68 * col + .32 * tone[..., None]) * .78

    height = -.006 * joint - .0025 * plank_line + .0015 * (panel - .5) + .0012 * (mottle - .5) + .002 * screw
    rough = .62 + .10 * (grain - .5) + .16 * wear + .10 * stain[..., 0] - .22 * peel
    metal = np.clip(.55 * peel + .10 * wear, 0, 1)
    ao = 1 - .35 * joint - .10 * plank_line
    return col, height, np.stack([ao, np.clip(rough, .3, .95), metal], -1), px


def main():
    out = Path(sys.argv[1])
    size = int(sys.argv[2]) if len(sys.argv) > 2 else 4096
    out.mkdir(parents=True, exist_ok=True)
    col, height, orm, px = build(size)
    write_png(out / 'Reflector_Panels_Diffuse.png', col)
    write_png(out / 'Reflector_Panels_Normal.png', normal_from_height(height, px))
    write_png(out / 'Reflector_Panels_ORM.png', orm)
    print('reflector', size, {p.name: p.stat().st_size // 1024 for p in out.glob('Reflector_Panels_*.png')})


if __name__ == '__main__':
    main()
