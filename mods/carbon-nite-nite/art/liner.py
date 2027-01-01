"""Pack the approved off-white stencil beside the solid indicator swatches."""
from pathlib import Path

# In the 2048-square atlas, the window occupies the bottom 128 rows of tile 7.
# Keep 48 columns on the left for the three lights. Turn the liner sideways.
ORIGIN = (568, 1544)
WIDTH, HEIGHT = 368, 448
PADDING = 8


def liner_uv(x, z):
    return ((ORIGIN[0] + HEIGHT * (.5 - z / 1.32)) / 2048,
            1 - (ORIGIN[1] + WIDTH * (.5 - x / .832)) / 2048)


def bake(maps):
    import numpy as np
    from PIL import Image

    with Image.open(Path(__file__).with_name('cake-mask.png')) as mask:
        assert mask.mode == 'L' and mask.size == (WIDTH, HEIGHT)
        coverage = np.asarray(mask, dtype='f')[..., None] / 255
    # Match the physical coordinates on the original liner steel (tile 2).
    x, y = 512 * .984 * .416 / 1.48, 512 * .984 * .66 / 1.48
    box = (256-x, 768-y, 256+x, 768+y)
    for channel, atlas in maps.items():
        steel = atlas.resize((WIDTH, HEIGHT), Image.Resampling.BICUBIC, box=box)
        # The original steel island on these boxes runs from right to left.
        data = np.asarray(steel, dtype='f')[:, ::-1] / 255
        if channel == 'Diffuse':
            linear = np.where(data <= .04045, data / 12.92, ((data + .055) / 1.055)**2.4)
            linear += coverage * (np.array([.876, .816, .689]) - linear)
            data = np.where(linear <= .0031308, linear * 12.92, 1.055 * linear**(1/2.4) - .055)
        elif channel == 'ORM':
            # Leave occlusion intact. The matte enamel covers bare metal.
            data[..., 1:] += coverage * (np.array([.78, .025]) - data[..., 1:])
        elif channel == 'Normal':
            # Mirror X before the quarter turn, keeping the original scratches.
            data[..., :2] = 1 - data[..., 1::-1]
        else:
            assert channel == 'Emissive' and not data.any()
        packed = np.pad(np.rot90(data), ((PADDING, PADDING), (PADDING, PADDING), (0, 0)), mode='edge')
        atlas.paste(Image.fromarray(np.round(packed * 255).astype('uint8')),
                    (ORIGIN[0] - PADDING, ORIGIN[1] - PADDING))
