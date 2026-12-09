"""Writes the test logos the in-game scenarios load (tests/game/logos): one horizontal, one vertical and one square
PNG with an arrow pointing to the image's top and a stripe on its left, so a picture shows at a glance which way a
placed logo is turned and whether it is mirrored. Standard library only: python tools/make-test-logos.py"""
import os
import struct
import sys
import zlib


def png(path, width, height, pixel):
    rows = bytearray()
    for y in range(height):
        rows.append(0)
        for x in range(width):
            rows.extend(pixel(x, y))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)
    data = (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(bytes(rows), 9))
            + chunk(b"IEND", b""))
    with open(path, "wb") as f:
        f.write(data)


def logo(width, height, colour):
    border = max(4, min(width, height) // 24)
    stripe = max(8, width // 10)
    def pixel(x, y):
        if x < border or y < border or x >= width - border or y >= height - border:
            return (20, 20, 20, 255)
        if x < border + stripe:
            return (255, 255, 255, 255)
        # Arrow pointing up: a triangle head over a shaft, centred.
        cx, top = width / 2, height * 0.12
        head = height * 0.38
        half = min(width, height) * 0.28
        if top <= y < top + head and abs(x - cx) <= half * (y - top) / head:
            return (255, 255, 255, 255)
        if top + head <= y < height * 0.88 and abs(x - cx) <= half * 0.35:
            return (255, 255, 255, 255)
        return (*colour, 255)
    return pixel


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "tests", "game", "logos")
    os.makedirs(out, exist_ok=True)
    for name, w, h, colour in (("wide-banner.png", 512, 128, (230, 60, 140)),
                               ("tall-tower.png", 128, 512, (40, 160, 230)),
                               ("square-badge.png", 256, 256, (250, 190, 30))):
        png(os.path.join(out, name), w, h, logo(w, h, colour))
        print(os.path.join(out, name))


if __name__ == "__main__":
    main()
