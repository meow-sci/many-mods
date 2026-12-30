"""Photograph walking soles or all impact wear variants on Luna after the save scenario."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import struct
import subprocess
import argparse


def gallery(seed, impacts):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    if impacts:
        for i in range(18):
            # Hold pressure and slip constant so that each column isolates surface wear.
            centre = [a + .78*(i%6-3)*b + 1.08*(1-i//6)*c for a,b,c in zip(p, right, (x,y,z))]
            rows.append(b"\x04Luna"+mark.pack(*centre,x,y,z,nx,ny,nz,i+12)+bytes([240, 180 if i%6>=4 else 0]))
        return gzip.compress(struct.pack("<4sHi", b"OSS1", 4, len(rows))+b"".join(rows)+data[-4:])
    for i in range(10):
        centre = [a + .24*(i%5-2)*b + .35*(1-i//5)*c for a,b,c in zip(p, right, (x,y,z))]
        rows.append(b"\x04Luna"+mark.pack(*centre, x,y,z,nx,ny,nz, i+1))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--impacts", action="store_true")
    impacts = parser.parse_args().impacts
    count, back, fov, tile, name = (18,8,69,21,"impact-wear") if impacts else (10,2,19,8,"walking-soles")
    original = FILE.read_bytes()
    fixture = gallery(original, impacts)
    try:
        FILE.write_bytes(fixture)
        call("game.load", "name=one-small-step-test")
        call("bridge.wait", "frames=30")
        call("ui.set", "visible=false")
        assert call("steps.state")["count"] == count
        frame = ["through=9"] if impacts else []
        assert call("steps.inspect", f"back={back}", f"fov={fov}", *frame)["tile"] == tile
        call("bridge.wait", "frames=10")
        assert call("steps.state")["submitted"] == count
        subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                        "shot","--out",f".harness/{name}.png"],cwd=ROOT,check=True)
    finally:
        FILE.write_bytes(original)
        call("game.load", "name=one-small-step-test")
