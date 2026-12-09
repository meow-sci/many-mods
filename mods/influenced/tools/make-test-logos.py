"""Writes the test logos the in-game scenarios load (tests/game/logos): one horizontal, one vertical and one square
PNG with an arrow pointing to the image's top and a stripe on its left, so a picture shows at a glance which way a
placed logo is turned and whether it is mirrored. Also the GIFs (tests/game/gifs): a 12-frame spinner whose hand
turns and whose colour steps round the wheel each frame (so a screenshot shows which frame is drawn), a 640 x 640,
32-frame one that takes a moment to build, and a single-frame GIF. Standard library only: python tools/make-test-logos.py"""
import math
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


def lzw(indices, min_code_size):
    """GIF LZW: the image's palette indices as variable-width codes, packed least significant bit first."""
    clear, end = 1 << min_code_size, (1 << min_code_size) + 1
    table = {bytes([i]): i for i in range(clear)}
    size, next_code = min_code_size + 1, end + 1
    out, bits, nbits = bytearray(), 0, 0
    def emit(code):
        nonlocal bits, nbits
        bits |= code << nbits
        nbits += size
        while nbits >= 8:
            out.append(bits & 0xFF)
            bits >>= 8
            nbits -= 8
    emit(clear)
    run = b""
    for i in indices:
        grown = run + bytes([i])
        if grown in table:
            run = grown
            continue
        emit(table[run])
        if next_code < 4096:
            table[grown] = next_code
            next_code += 1
            if next_code > (1 << size) and size < 12:
                size += 1
        else:
            emit(clear)
            table = {bytes([j]): j for j in range(clear)}
            size, next_code = min_code_size + 1, end + 1
        run = bytes([i])
    if run:
        emit(table[run])
    emit(end)
    if nbits:
        out.append(bits & 0xFF)
    return bytes(out)


def gif(path, width, height, palette, frames, delay_cs):
    """palette: up to 256 RGB tuples (index 0 transparent); frames: functions (x, y) -> palette index."""
    bits = max(1, (len(palette) - 1).bit_length())
    table = list(palette) + [(0, 0, 0)] * ((1 << bits) - len(palette))
    data = bytearray(b"GIF89a" + struct.pack("<HHBBB", width, height, 0x80 | 0x70 | (bits - 1), 0, 0))
    for r, g, b in table:
        data += bytes((r, g, b))
    if len(frames) > 1:
        data += bytes((0x21, 0xFF, 0x0B)) + b"NETSCAPE2.0" + bytes((3, 1, 0, 0, 0))  # loop forever
    for frame in frames:
        # Graphic control: dispose to background, transparent index 0, delay in hundredths of a second.
        data += bytes((0x21, 0xF9, 0x04, 0x09)) + struct.pack("<H", delay_cs) + bytes((0, 0))
        data += bytes((0x2C,)) + struct.pack("<HHHHB", 0, 0, width, height, 0)
        code_size = max(2, bits)
        packed = lzw(bytes(frame(x, y) for y in range(height) for x in range(width)), code_size)
        data += bytes((code_size,))
        for at in range(0, len(packed), 255):
            block = packed[at:at + 255]
            data += bytes((len(block),)) + block
        data += bytes((0,))
    data += bytes((0x3B,))
    with open(path, "wb") as f:
        f.write(data)


def spinner(size, steps):
    """A disc whose colour and hand step round by one twelfth each frame; a white rim; transparent outside."""
    palette = [(0, 0, 0), (255, 255, 255), (20, 20, 20)]
    for i in range(steps):
        r, g, b = (int(255 * max(0.0, min(1.0, 2 - abs(((i / steps * 6 + k) % 6) - 3)))) for k in (0, 4, 2))
        palette.append((r, g, b))
    def frame(i):
        angle = 2 * math.pi * i / steps
        hx, hy = math.sin(angle), -math.cos(angle)
        def pixel(x, y):
            dx, dy = x - size / 2 + 0.5, y - size / 2 + 0.5
            d = math.hypot(dx, dy)
            if d > size * 0.48:
                return 0
            if d > size * 0.43:
                return 1
            along = dx * hx + dy * hy
            if 0 <= along < size * 0.4 and abs(dx * hy - dy * hx) < size * 0.05:
                return 2
            return 3 + i
        return pixel
    return palette, [frame(i) for i in range(steps)]


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "tests", "game", "logos")
    os.makedirs(out, exist_ok=True)
    for name, w, h, colour in (("wide-banner.png", 512, 128, (230, 60, 140)),
                               ("tall-tower.png", 128, 512, (40, 160, 230)),
                               ("square-badge.png", 256, 256, (250, 190, 30))):
        png(os.path.join(out, name), w, h, logo(w, h, colour))
        print(os.path.join(out, name))
    gifs = os.path.join(out, "..", "gifs")
    os.makedirs(gifs, exist_ok=True)
    palette, frames = spinner(192, 12)
    gif(os.path.join(gifs, "spinner.gif"), 192, 192, palette, frames, 8)
    # Big enough that building it takes a second or so: the scenario photographs the Loading hint meanwhile.
    palette, frames = spinner(640, 32)
    gif(os.path.join(gifs, "big-spinner.gif"), 640, 640, palette, frames, 4)
    gif(os.path.join(gifs, "still-gif.gif"), 256, 128, [(0, 0, 0), (255, 255, 255), (120, 60, 200)],
        [lambda x, y: 1 if (x // 32 + y // 32) % 2 else 2], 0)
    print(gifs)


if __name__ == "__main__":
    main()
