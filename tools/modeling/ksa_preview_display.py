"""Convert scene-linear Blender frames with KSA's default SDR Hable curve."""

from pathlib import Path

import numpy as np
import OpenImageIO as oiio


def transfer(rgb):
    """HableFilmicToneCurve.UserCurveParams defaults, exposure 1.25 and display gamma 2.2."""
    # The shoulder strength clamps to 1, collapsing the linear interval between the toe and shoulder.
    toe = 0.5 * 0.5**2.2
    grey = 0.5 * toe
    white = toe + 2**0.5 - grey
    join = toe / white
    peak = 1.25
    exponent = (2 - join) / (peak - grey)
    norm = peak - (peak - grey) * (1 / (2 - join))**exponent
    x = np.maximum(rgb, 0) * (1.25 / white)
    low = grey * np.power(np.minimum(x / join, 1), join / grey)
    high = peak - (peak - grey) * np.power(np.maximum((2 - x) / (2 - join), 0), exponent)
    return np.power(np.clip(np.where(x < join, low, high) / norm, 0, 1), 1 / 2.2)


def scattered(rgb):
    """Approximate highlight bloom with two radii in scene-linear space."""
    h, w = rgb.shape[:2]
    image = oiio.ImageBuf(np.maximum(rgb - 0.10, 0).copy())
    layers = []
    for scale, sigma, weight in [(4, 2.8, 0.075), (12, 3.4, 0.046)]:
        small = oiio.ImageBufAlgo.resize(image, roi=oiio.ROI(0, w // scale, 0, h // scale, 0, 1, 0, 3))
        kernel = oiio.ImageBufAlgo.make_kernel('gaussian', 2 * sigma + 1, 2 * sigma + 1)
        blurred = oiio.ImageBufAlgo.convolve(small, kernel)
        radial = oiio.ImageBufAlgo.resize(blurred, roi=oiio.ROI(0, w, 0, h, 0, 1, 0, 3))
        layers.append(radial.get_pixels(oiio.FLOAT) * weight)
    return rgb + sum(layers)


def render_hable(dest: Path, glow=False, transparent=False):
    """Read the half-float EXR and write the final display PNG beside it."""
    source = oiio.ImageInput.open(str(dest.with_suffix('.exr')))
    if not source:
        raise RuntimeError(oiio.geterror())
    try:
        pixels = source.read_image(format=oiio.FLOAT)
        buffer = pixels[..., :3]
    finally:
        source.close()
    if transparent:
        if pixels.shape[2] < 4:
            raise RuntimeError("Transparent KSA previews need an RGBA EXR")
        alpha = np.clip(pixels[..., 3:4], 0, 1)
        buffer = np.divide(buffer, alpha, out=np.zeros_like(buffer), where=alpha > 1e-6)
    if glow and not transparent:
        buffer = scattered(buffer)
    display = transfer(buffer)
    if transparent:
        display = np.concatenate((display, alpha), axis=2)
    png = str(dest.with_suffix('.png'))
    output = oiio.ImageOutput.create(png)
    spec = oiio.ImageSpec(display.shape[1], display.shape[0], display.shape[2], oiio.UINT8)
    spec.attribute('oiio:ColorSpace', 'sRGB')
    if transparent:
        spec.attribute('oiio:UnassociatedAlpha', 1)
    if not output.open(png, spec):
        raise RuntimeError(output.geterror())
    try:
        if not output.write_image(np.rint(255 * display).astype(np.uint8)):
            raise RuntimeError(output.geterror())
    finally:
        output.close()
