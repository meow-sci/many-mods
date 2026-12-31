"""Photograph walking soles, a landing pair or impacts after the save (Luna) or mars scenario."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import struct
import subprocess
import argparse


def gallery(seed, impacts, soft=False, body=b"Luna", landing=False):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, body)
    prefix = data[10:15]  # Length and body ID of the sampled ground plane.
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    if impacts:
        for i in range(18):
            # Hold pressure and slip constant so that each column isolates surface wear.
            centre = [a + .78*(i%6-3)*b + 1.08*(1-i//6)*c for a,b,c in zip(p, right, (x,y,z))]
            # Mirror soft stationary contacts to exercise negative atlas IDs.
            slip = 180 if i%6 >= 4 else (128 if soft else 0)
            rows.append(prefix+mark.pack(*centre,x,y,z,nx,ny,nz,i+12)+bytes([96 if soft else 240, slip]))
        return gzip.compress(struct.pack("<4sHi", b"OSS1", 4, len(rows))+b"".join(rows)+data[-4:])
    tiles = (-11, 11) if landing else range(1, 11)
    for i, tile in enumerate(tiles):
        u, v = (.24*(i-.5), 0) if landing else (.24*(i%5-2), .35*(1-i//5))
        centre = [a + u*b + v*c for a,b,c in zip(p, right, (x,y,z))]
        rows.append(prefix+mark.pack(*centre, x,y,z,nx,ny,nz, tile))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mars", action="store_true", help="Use the daylight Mars save")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--landing", action="store_true", help="Frame a matched left and right landing pair")
    mode.add_argument("--impacts", action="store_true")
    mode.add_argument("--soft-impacts", action="store_true", help="Use low force and mirror stationary impacts")
    args = parser.parse_args()
    impacts = args.impacts or args.soft_impacts
    if impacts:
        count, back, fov, tile, frame = 18, 8, 69, 21, ["through=9"]
        name = "soft-impacts" if args.soft_impacts else "impact-wear"
    elif args.landing:
        count, back, fov, tile, frame = 2, 0, 11, 11, ["landing=true"]
        name = "landing-soles"
    else:
        count, back, fov, tile, frame = 10, 2, 19, 8, []
        name = "walking-soles"
    slot = "one-small-step-mars" if args.mars else FILE.parent.name
    path = FILE.parent.parent / slot / FILE.name
    original = path.read_bytes()
    fixture = gallery(original, impacts, args.soft_impacts, b"Mars" if args.mars else b"Luna", landing=args.landing)
    if args.mars:
        name = "mars-" + name
    try:
        path.write_bytes(fixture)
        call("game.load", f"name={slot}")
        call("bridge.wait", "frames=30")
        call("ui.set", "visible=false")
        assert call("steps.state")["count"] == count
        assert call("steps.inspect", f"back={back}", f"fov={fov}", *frame)["tile"] == tile
        call("bridge.wait", "frames=10")
        assert call("steps.state")["submitted"] == count
        subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                        "shot","--out",f".harness/{name}.png"],cwd=ROOT,check=True)
    finally:
        path.write_bytes(original)
        call("game.load", f"name={slot}")
