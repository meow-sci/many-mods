"""Build Foldpaw's original handheld model and both charge palettes (stdlib)."""
import argparse
import json
import math
from pathlib import Path
import struct
import zlib

ASSETS = Path(__file__).resolve().parents[1] / "Assets"
RUBBER, INK, SLATE, STEEL, BRASS, PORCELAIN, LIGHT, CORE = range(8)
# sRGB swatches, roughness, metallic. The last two change with the next shot.
SURFACES = [
    ("151421", 201, 0), ("292639", 105, 30), ("494860", 115, 90),
    ("a4b0be", 76, 196), ("df9859", 82, 180), ("fff1d8", 100, 0),
    ("ff188d", 58, 0), ("ffafd7", 30, 0),
]


def palettes():
    orm = [(255, roughness, metal) for _, roughness, metal in SURFACES]
    yield "ORM", orm
    for name, lamp, core in [("Pink", "ff188d", "ffafd7"), ("Yellow", "ffe11d", "fff5a0")]:
        palette = [bytes.fromhex(rgb) for rgb, _, _ in SURFACES[:LIGHT]]
        palette.extend([bytes.fromhex(lamp), bytes.fromhex(core)])
        yield name, palette
        yield name + "Emission", [(0, 0, 0)] * LIGHT + palette[LIGHT:]


def png(palette):
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    row = b"\0" + b"".join((bytes(c) + b"\xff") * 32 for c in palette)
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">2I5B", 256, 32, 8, 6, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(row * 32)) + chunk(b"IEND", b""))


def subtract(a, b):
    return tuple(i - j for i, j in zip(a, b))


def unit(v):
    magnitude = math.hypot(*v)
    if magnitude < 1e-8:
        raise ValueError("Degenerate face")
    return tuple(c / magnitude for c in v)


def cross(a, b):
    x, y, z = a
    i, j, k = b
    return (y*k - z*j, z*i - x*k, x*j - y*i)


class Mesh:
    def __init__(self):
        self.positions, self.normals, self.tangents, self.uvs, self.indices = [], [], [], [], []

    def face(self, surface, a, b, c, d=None):
        edge = subtract(b, a)
        normal = unit(cross(edge, subtract(c, a)))
        tangent = (*unit(edge), 1)
        start = len(self.positions)
        self.indices.extend([start, start+1, start+2])
        if d is not None:
            unit(cross(subtract(c, a), subtract(d, a)))
            self.indices.extend([start, start+2, start+3])
        for point, u, v in [(a, .25, .25), (b, .75, .25), (c, .75, .75), (d, .25, .75)]:
            if point is not None:
                self.positions.append(tuple(mm / 1000 for mm in point))
                self.normals.append(normal)
                self.tangents.append(tangent)
                self.uvs.append(((surface + u) / 8, v))

    def lathe(self, profile, sides=16, place=lambda x, y, z: (x, y, z)):
        """Revolve a closed (z, radius, outgoing surface) profile about +Z, in mm."""
        def point(i, z, radius):
            angle = math.tau * (i + .5) / sides
            return place(radius * math.cos(angle), radius * math.sin(angle), z)

        for (z, r, surface), (end, radius, _) in zip(profile, profile[1:] + profile[:1]):
            if r == radius == 0:
                continue
            for i in range(sides):
                a, b = point(i, z, r), point(i+1, z, r)
                c, d = point(i+1, end, radius), point(i, end, radius)
                if r == 0:
                    self.face(surface, a, c, d)
                elif radius == 0:
                    self.face(surface, a, b, c)
                else:
                    self.face(surface, a, b, c, d)

    def block(self, surface, centre, size, roll=0):
        cx, cy, cz = centre
        x, y, z = (v / 2 for v in size)
        co, si = math.cos(roll), math.sin(roll)
        def section(w):
            return [(cx + co*u - si*v, cy + si*u + co*v, cz + w)
                    for u, v in [(x, -y), (x, y), (-x, y), (-x, -y)]]
        back, front = section(-z), section(z)
        self.face(surface, *back[::-1])
        self.face(surface, *front)
        for i in range(4):
            self.face(surface, back[i-1], back[i], front[i], front[i-1])


def projector():
    mesh = Mesh()
    # The +Z axis passes through the two open field coils. The origin is at the lip.
    # Recessed, bevelled battery housing and a luminous cap visible from behind the kitten.
    mesh.lathe([(-313, 0, CORE), (-313, 13, LIGHT), (-315, 22, INK),
                (-315, 30, STEEL), (-310, 35, SLATE), (-296, 35, LIGHT),
                (-286, 35, INK), (-283, 41, INK), (-158, 41, STEEL),
                (-153, 35, RUBBER), (-153, 0, INK)], 12)
    mesh.lathe([(-286, 40, PORCELAIN), (-276, 49, PORCELAIN), (-179, 49, PORCELAIN),
                (-169, 41, INK), (-169, 38, INK), (-286, 38, INK)], 8)
    # Suspended charge chamber, layered brass rails and recessed lens.
    mesh.lathe([(-162, 0, INK), (-162, 36, SLATE), (-152, 36, BRASS),
                (-147, 32, INK), (-141, 31, LIGHT), (-92, 31, INK),
                (-86, 36, SLATE), (-73, 36, STEEL), (-68, 31, RUBBER),
                (-68, 26, LIGHT), (-72, 20, INK), (-72, 13, CORE),
                (-66, 9, CORE), (-65, 0, INK)], 24)
    for z in (-133, -123, -113, -103):
        mesh.lathe([(z, 29, INK), (z, 33, BRASS), (z+3, 33, INK), (z+3, 29, INK)])
    for i in range(4):
        angle = math.tau * (i + .5) / 4
        mesh.block(INK, (24*math.cos(angle), 24*math.sin(angle), -117), (10, 14, 72), angle)
    # Octagonal field coils tied to the shroud by two insulated spines.
    for z, r in [(-42, 57), (-20, 66)]:
        mesh.lathe([(z, r-6, STEEL), (z+5, r, INK), (z+9, r, LIGHT),
                    (z+15, r, INK), (z+20, r-5, PORCELAIN), (z+20, r-11, LIGHT),
                    (z+16, r-15, INK), (z, r-15, INK)], 8)
    for sign in (-1, 1):
        mesh.block(SLATE, (0, sign*39, -94), (16, 13, 166))
        mesh.block(BRASS, (0, sign*48, -30), (21, 14, 44))
        mesh.block(INK, (sign*46, 0, -236), (5, 23, 77))
        mesh.block(LIGHT, (sign*49, 0, -246), (3, 11, 49))
        for z in (-214, -204):
            mesh.block(CORE, (sign*49, 0, z), (3, 11, 5))
        for z in (-265, -252, -239, -226, -213):
            mesh.block(INK, (sign*32, 32, z), (17, 3, 6), -sign*math.pi/4)
        mesh.block(INK, (sign*13, 46, -260), (8, 22, 30), -sign*.28)
        mesh.block(BRASS, (sign*15, 55, -260), (9, 6, 31), -sign*.28)
    mesh.block(LIGHT, (0, 46, -216), (11, 4, 48))
    # Grip centre (0,-94,-235), with finger ridges and a lipped pommel.
    def handle(x, y, z):
        return x, z, -235 - y + .20*(z+94)
    mesh.lathe([(-164, 0, SLATE), (-164, 23, STEEL), (-159, 27, INK),
                (-148, 27, LIGHT), (-144, 25, RUBBER), (-140, 21, RUBBER),
                (-56, 19, SLATE), (-49, 25, INK), (-31, 25, RUBBER),
                (-31, 0, INK)], 12, handle)
    for y in range(-132, -62, 10):
        mesh.lathe([(y, 18, INK), (y+2, 22, INK), (y+6, 22, RUBBER), (y+8, 18, INK)], 12, handle)
    mesh.block(BRASS, (0, -57, -191), (11, 28, 10))
    mesh.block(INK, (0, -66, -162), (14, 53, 10))
    mesh.block(INK, (0, -90, -187), (14, 9, 59))
    return mesh


def glb(mesh):
    binary, views, accessors = bytearray(), [], []
    for rows, kind, length in [(mesh.positions, "VEC3", 3), (mesh.normals, "VEC3", 3),
                               (mesh.tangents, "VEC4", 4), (mesh.uvs, "VEC2", 2),
                               (mesh.indices, "SCALAR", 1)]:
        indices = kind == "SCALAR"
        offset = len(binary)
        if indices:
            binary.extend(struct.pack(f"<{len(rows)}I", *rows))
        else:
            for row in rows:
                binary.extend(struct.pack(f"<{length}f", *(round(v, 7) or 0 for v in row)))
        accessors.append(dict(bufferView=len(views), componentType=5125 if indices else 5126,
                              count=len(rows), type=kind))
        views.append(dict(buffer=0, byteOffset=offset, byteLength=len(binary)-offset,
                          target=34963 if indices else 34962))
    axes = list(zip(*mesh.positions))
    accessors[0].update(min=[round(min(c), 7) for c in axes], max=[round(max(c), 7) for c in axes])
    attributes = dict(POSITION=0, NORMAL=1, TANGENT=2, TEXCOORD_0=3)
    primitive = dict(attributes=attributes, indices=4, material=0, mode=4)
    model = dict(asset=dict(version="2.0", generator="foldpaw/tools/projector.py"),
                 scene=0, scenes=[dict(nodes=[0])], nodes=[dict(name="Foldpaw", mesh=0)],
                 meshes=[dict(name="Foldpaw", primitives=[primitive])],
                 materials=[dict(name="Charge", pbrMetallicRoughness={})],
                 buffers=[dict(byteLength=len(binary))], bufferViews=views, accessors=accessors)
    header = json.dumps(model, separators=(",", ":")).encode()
    header += b" " * (-len(header) % 4)
    return (struct.pack("<4sIII4s", b"glTF", 2, 28+len(header)+len(binary), len(header), b"JSON")
            + header + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Verify committed assets without writing")
    check = parser.parse_args().check
    mesh = projector()
    files = {"Projector.glb": glb(mesh)}
    files.update({name + ".png": png(palette) for name, palette in palettes()})
    for filename, data in files.items():
        path = ASSETS / filename
        if check:
            current = path.read_bytes()
            if filename.endswith(".png"):
                # PNG compression varies across zlib versions. Compare the IHDR and scanlines.
                if current[:33] == data[:33] and zlib.decompress(current[41:-16]) == zlib.decompress(data[41:-16]):
                    continue
            if current != data:
                raise SystemExit(f"Regenerate {path} with {__file__}")
        else:
            path.write_bytes(data)
    print(f"Foldpaw projector: {len(mesh.indices)//3} triangles, {len(files)-1} texture maps")


if __name__ == "__main__":
    main()
