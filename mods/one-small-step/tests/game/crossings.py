"""Place controlled overlaps on the saved terrain tangent. Run after save.json, on the isolated default instance."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import math
import struct
import subprocess


def crossings(seed):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    # Separate groups, most recent tread centred over each older impression.
    for group, angles in enumerate(([25, 0], [90, 0], [45, -55, 0], [90, -60, 40, 12, -30, 0])):
        for j, degrees in enumerate(angles):
            angle = math.radians(degrees)
            offset = (len(angles)-1-j)*.019
            centre = [a + (.54*group+offset)*b - offset*c for a,b,c in zip(p, right, (x,y,z))]
            f = [math.cos(angle)*a + math.sin(angle)*b for a,b in zip((x,y,z), right)]
            rows.append(b"\x04Luna"+mark.pack(*centre, *f, nx, ny, nz, [-2,1,-8,10,-2,1][j]))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    original = FILE.read_bytes()
    fixture = crossings(original)
    try:
        FILE.write_bytes(fixture)
        call("game.load", "name=one-small-step-test")
        call("bridge.wait", "frames=30")
        assert call("steps.state")["count"] == 13
        for back, name in ((11,"25"),(9,"90"),(6,"three"),(0,"six")):
            call("steps.inspect", f"back={back}", "fov=8")
            call("bridge.wait", "frames=8")
            subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                            "shot","--out",f".harness/cross-{name}.png","--max-width","640"],cwd=ROOT,check=True)
    finally:
        FILE.write_bytes(original)
        call("game.load", "name=one-small-step-test")
