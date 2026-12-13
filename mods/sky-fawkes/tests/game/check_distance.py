#!/usr/bin/env python3
"""The same look near, medium and far, in the pictures of the distance-look scenario.

    python check_distance.py <folder with the pictures of a run>

Needs Pillow and numpy. Each view has a picture with the effect and one without; their difference is the plasma alone,
without the stars. The scenario looks at the craft from the side, so its trail lies across the picture and a nearer
picture is the farther one enlarged. For each pair of distances the nearer picture is shrunk to the craft size of the
farther one, and over the part both show these are compared:

  hue         the mean colour of the head and of the tail
  width       how wide the tail is at twelve places along it: the part brighter than half the brightest there,
              so that the game's bloom, which is as many pixels wide at every distance, does not count
  brightness  how much light each of those places gives
  strands     how much the light varies across the tail, beyond its smooth shape over a fifth of the craft's size
  picture     the two pictures pixel for pixel (reported; it also counts the stars the glow hides)

A picture named <distance>first is of gas that started at that distance, and is compared with the one that was
approached from near.
"""
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image

# The most two distances may differ by. With boxes that shrank with the distance (before this check) the pairs were up
# to 0.05 apart in hue, 1.34 in width, 1.85 in brightness and 0.14 in strands; with one box 0.03, 0.07, 0.11 and 0.04.
MOST = {"hue": 0.04, "width": 0.14, "brightness": 0.25, "strands": 0.06}
PLACES = 12
FAINT = 0.08  # a place whose brightest is under this has no width to speak of
LUMA = np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)


def plasma(folder: Path, stem: str) -> Image.Image:
    on = np.asarray(Image.open(next(folder.rglob(f"*-{stem}-on.png"))).convert("RGB"), dtype=np.int16)
    off = np.asarray(Image.open(next(folder.rglob(f"*-{stem}-off.png"))).convert("RGB"), dtype=np.int16)
    return Image.fromarray(np.clip(on - off, 0, 255).astype(np.uint8))


def middle(picture: np.ndarray, height: int, width: int) -> np.ndarray:
    y, x = (picture.shape[0] - height) // 2, (picture.shape[1] - width) // 2
    return picture[y:y + height, x:x + width]


def pair(near: Image.Image, far: Image.Image, scale: float) -> tuple[np.ndarray, np.ndarray, float]:
    """The nearer picture shrunk to the farther one's craft size, the same part of the farther one, and the height of
    the nearer frame in those pixels."""
    size = (max(round(near.width * scale), 8), max(round(near.height * scale), 8))
    a = np.asarray(near.resize(size, Image.LANCZOS), dtype=np.float32) / 255.0
    b = middle(np.asarray(far, dtype=np.float32) / 255.0, size[1], size[0])
    return a, b, float(size[1])


def statistics(rgb: np.ndarray, unit: float, craft: float) -> dict:
    """unit: the height of the nearer frame in these pixels; craft: a length that follows the craft's size in them."""
    height, width, _ = rgb.shape
    light = rgb @ LUMA
    cx = width / 2.0

    def colour(x0: float, x1: float) -> np.ndarray:
        part = rgb[:, int(cx + x0 * unit):int(cx + x1 * unit)].reshape(-1, 3)
        total = part.sum()
        return part.sum(axis=0) / total if total > 1e-6 else np.full(3, 1.0 / 3.0)

    edges = np.linspace(0.10, 0.80, PLACES + 1)
    widths, amounts = [], []
    for i in range(PLACES):
        part = light[:, int(cx + edges[i] * unit):max(int(cx + edges[i + 1] * unit), int(cx + edges[i] * unit) + 1)]
        column = part.mean(axis=1, keepdims=True)
        total = float(column.sum())
        amounts.append(total / unit)
        widths.append(float((column >= 0.5 * column.max()).sum()) / unit if column.max() >= FAINT else 0.0)

    # Across the tail: what is left of each column when its smooth shape is taken away.
    tail = light[:, int(cx + 0.12 * unit):int(cx + 0.80 * unit)]
    reach = max(int(round(craft)), 1)
    kernel = np.ones(2 * reach + 1, dtype=np.float32) / (2 * reach + 1)
    smooth = np.apply_along_axis(lambda c: np.convolve(np.pad(c, reach, mode="edge"), kernel, mode="valid"), 0, tail)
    lit = smooth > 0.06
    strands = float(np.sqrt(((tail - smooth)[lit] ** 2).mean()) / max(float(smooth[lit].mean()), 1e-6)) if lit.sum() > 20 else 0.0
    return {"head": colour(-0.30, 0.10), "tail": colour(0.10, 0.80), "widths": np.array(widths), "amounts": np.array(amounts),
            "strands": strands, "light": light}


def compare(a: dict, b: dict) -> dict:
    wide = (a["widths"] > 0.0) & (b["widths"] > 0.0)  # where the tail has faded there is no width to speak of
    return {
        "hue": float(max(np.abs(a["head"] - b["head"]).sum(), np.abs(a["tail"] - b["tail"]).sum()) / 2.0),
        "width": float((np.abs(a["widths"] - b["widths"])[wide] / a["widths"][wide]).mean()) if wide.any() else 0.0,
        "brightness": float(np.abs(a["amounts"] - b["amounts"]).sum() / max(float(a["amounts"].sum()), 1e-6)),
        "strands": abs(a["strands"] - b["strands"]),
        "picture": float(np.abs(a["light"] - b["light"]).sum() / max(float(a["light"].sum()), 1e-6)),
    }


def main() -> int:
    folder = Path(sys.argv[1])
    views: dict[str, dict[str, float]] = {}
    for path in sorted(folder.rglob("*-on.png")):
        found = re.match(r"^\d+-([a-z]+)-([0-9.]+)(first)?-on$", path.stem)
        if found and not path.stem.endswith(".small"):
            views.setdefault(found.group(1), {})[found.group(2) + (found.group(3) or "")] = float(found.group(2))
    if not views:
        print(f"no pictures of the distance-look scenario in {folder}")
        return 2

    failed = 0
    for world, shots in views.items():
        names = sorted(shots, key=lambda n: (shots[n], n))
        pictures = {n: plasma(folder, f"{world}-{n}") for n in names}
        for i, near in enumerate(names):
            for far in names[i + 1:]:
                a, b, unit = pair(pictures[near], pictures[far], shots[near] / shots[far])
                craft = 0.2 * pictures[far].height / shots[far]
                result = compare(statistics(a, unit, craft), statistics(b, unit, craft))
                bad = [k for k, most in MOST.items() if result[k] > most]
                failed += bool(bad)
                numbers = "  ".join(f"{k} {result[k]:.3f}" + ("!" if k in bad else "") for k in result)
                print(f"{'FAIL' if bad else 'PASS'}: {world} {near} against {far}: {numbers}")
    print("at most: " + "  ".join(f"{k} {v}" for k, v in MOST.items()))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
