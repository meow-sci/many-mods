"""Use a repeated line of full impressions at matched camera distances. Run after save."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import struct
import subprocess
import sys


def trail(seed):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    for i in range(-18, 19):
        centre = [a + (.75+.12*(-1)**i)*b + i*.48*c for a,b,c in zip(p, right, (x,y,z))]
        rows.append(b"\x04Luna"+mark.pack(*centre, x,y,z,nx,ny,nz, [-2,1][i%2]))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    original = FILE.read_bytes()
    fixture = trail(original)
    tag = "before" if "--before" in sys.argv else "after"
    try:
        FILE.write_bytes(fixture)
        call("game.load", "name=one-small-step-test")
        call("bridge.wait", "frames=45")
        assert call("steps.state")["count"] == 37
        call("ui.set", "visible=false")
        for distance in (4, 9, 16):
            call("camera.orbit", "frame=Surface", "elevation=-69", "azimuth=180",
                 f"distance={distance}", "fieldOfView=50")
            call("bridge.wait", "frames=15")
            subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                            "shot","--out",f".harness/zoom-{tag}-{distance}.png","--max-width","720"],cwd=ROOT,check=True)
    finally:
        FILE.write_bytes(original)
        call("game.load", "name=one-small-step-test")
