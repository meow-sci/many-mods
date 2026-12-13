#!/usr/bin/env python3
"""Hard edges that the streamers draw in the pictures of the end-on-views scenario.

    python check_edges.py <folder with the pictures of a run>

Needs Pillow and numpy. Each view has a picture with the streamers and one without. What the streamers add is soft from
every side, so a step between two pixels in it is the edge of something flat. Steps along the craft's own outline, which
hides what is behind it, and round the stars do not count.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

STEP = 0.035        # least step of brightness over one pixel that shows as an edge
OWN = 0.02          # step in the picture without streamers that makes an edge the craft's
REACH = 4           # pixels round such a step that do not count
MOST = 400          # edge pixels of a view (1920 x 1080) that are let pass


def light(path: Path) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGB"), dtype=np.float32).max(axis=2) / 255.0


def steps(a: np.ndarray) -> np.ndarray:
    """How much more a pixel differs from the next than its surroundings do: 0 on an even slope."""
    out = np.zeros_like(a)
    for axis in (0, 1):
        d = np.diff(a, axis=axis, append=np.take(a, [-1], axis=axis))
        slope = (np.roll(d, 3, axis) + np.roll(d, -3, axis)) / 2.0
        out = np.maximum(out, np.abs(d - slope))
    return out


def near(mask: np.ndarray, reach: int) -> np.ndarray:
    for axis in (0, 1):
        mask = np.any([np.roll(mask, k, axis) for k in range(-reach, reach + 1)], axis=0)
    return mask


def edges(with_: Path, without: Path) -> int:
    bare = light(without)
    added = light(with_) - bare
    found = (steps(added) > STEP) & ~near(steps(bare) > OWN, REACH)
    found[:8], found[-8:], found[:, :8], found[:, -8:] = False, False, False, False
    return int(found.sum())


def main() -> int:
    folder = Path(sys.argv[1])
    views = sorted(folder.rglob("*-on.png"))
    if not views:
        print(f"no *-on.png in {folder}")
        return 2
    failed = 0
    for path in views:
        # The pictures of a run are numbered: the one without streamers is the next of its view.
        view = path.name.split("-", 1)[1].removesuffix("-on.png")
        count = edges(path, next(folder.rglob(f"*[0-9]-{view}-off.png")))
        failed += count > MOST
        print(f"{'FAIL' if count > MOST else 'PASS'}: {path.stem}: {count} edge pixels (at most {MOST})")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
