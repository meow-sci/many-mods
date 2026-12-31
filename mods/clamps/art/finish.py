"""Spatial wear masks for painted panels, blasted steel, hydraulics and tread."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parent
n = 512
rng = np.random.default_rng(726)
y, x = np.indices((n, n)) / n
edge = np.minimum.reduce([x, y, 1-x, 1-y])
maps = {k: Image.new("RGB", (4*n, 4*n)) for k in ("Diffuse", "Normal", "ORM")}


def noise(a, b=None):
    field = rng.normal(size=(b or a, a)).astype('f')
    return np.asarray(Image.fromarray(field).resize((n, n), Image.Resampling.BICUBIC))


for tile in range(16):
    foot = 4 <= tile < 8
    paint = tile < 8
    grain = noise(n)
    streak = noise(9, n)
    oxide = .48*noise(5) + .32*noise(17) + .2*noise(60)
    grit = .42*noise(30) + .29*noise(62) + .21*noise(140) + .16*grain
    wear = (.057 if foot else .029) * (1 + .52*oxide + grit)
    scars = Image.new("L", (n, n))
    pen = ImageDraw.Draw(scars)
    for _ in range(130 if foot else 57):
        a, b = rng.uniform(0, n, 2)
        length = rng.exponential(18)
        angle = rng.normal(0, .58)
        for i in range(rng.integers(1, 6)):
            b += rng.uniform(1, 5)
            pen.line((a, b, a+length*np.cos(angle), b+length*np.sin(angle)),
                     int(rng.uniform(50, 255)), width=int(rng.choice([1, 1, 2])))
    scuff = np.asarray(scars)/255
    bare = (edge < wear) | (scuff+grit*.22 > .83) | (grit > (1.5 if foot else 1.85))
    grime = np.clip(.15 + .24*oxide + .07*grit + .35*np.exp(-edge*15), 0, .74)
    if paint:
        rgb = np.where(bare[...,None], [168,161,148],
                       np.where((edge < wear+.009)[...,None], [85,46,34], [161,38,26]))
        rough = np.where(bare, 99, 131)
        metal = np.where(bare, 234, 12)
    elif tile == 13:
        rgb = np.array([34,35,36])
        rough, metal = 161, 35
    elif tile == 14:
        rgb = np.where((((x+y*.42)*5)%1 < .51)[...,None], [226,158,40], [32,31,29])
        rgb = np.where(bare[...,None], [125,119,110], rgb)
        rough, metal = 139, 25
    else:
        rgb = np.array([[164,167,170],[127,133,137],[100,106,112],[179,177,171],
                        [213,216,217],[0,0,0],[0,0,0],[73,76,80]][tile-8])
        rough, metal = (57 if tile == 12 else 107), 239
    light = 1-.48*grime + .065*oxide + .026*grain + (.018 if paint else .055)*streak
    color = rgb*light[...,None] + (scuff*35 + 7*grit)[...,None]
    height = (.026*grain + .038*streak + .048*grit - .38*scuff - (.42 if paint else .05)*bare)
    dy, dx = np.gradient(height)
    for channel, pixels in {
        "Diffuse": color, "Normal": np.stack([128-128*dx,128+128*dy,255-64*(dx*dx+dy*dy)],-1),
        "ORM": np.stack([255-48*grime, rough+55*grime+9*grain-38*scuff,metal*(1-grime*.35)],-1)
    }.items():
        maps[channel].paste(Image.fromarray(np.clip(pixels,0,255).astype('uint8')), ((tile%4)*n,(tile//4)*n))

for channel, atlas in maps.items():
    atlas.save(root / f"HD_{channel}.png")
