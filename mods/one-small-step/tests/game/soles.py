"""Photograph the ten walking IDs on the same terrain patch after the save scenario."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import struct
import subprocess


def gallery(seed):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    for i in range(10):
        centre = [a + .24*(i%5-2)*b + .35*(1-i//5)*c for a,b,c in zip(p, right, (x,y,z))]
        rows.append(b"\x04Luna"+mark.pack(*centre, x,y,z,nx,ny,nz, i+1))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    original = FILE.read_bytes()
    fixture = gallery(original)
    try:
        FILE.write_bytes(fixture)
        call("game.load", "name=one-small-step-test")
        call("bridge.wait", "frames=30")
        call("ui.set", "visible=false")
        assert call("steps.state")["count"] == 10
        assert call("steps.inspect", "back=2", "fov=19")["tile"] == 8
        call("bridge.wait", "frames=10")
        subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                        "shot","--out",".harness/walking-soles.png"],cwd=ROOT,check=True)
    finally:
        FILE.write_bytes(original)
        call("game.load", "name=one-small-step-test")
