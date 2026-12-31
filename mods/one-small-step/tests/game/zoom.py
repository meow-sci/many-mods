"""Compare full treads at matched distances after the save (Luna) or mars scenario."""
from capacity import FILE, ROOT, AGENT, call
import gzip
import struct
import subprocess
import sys


def trail(seed, body):
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, body)
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    rows = []
    for i in range(-18, 19):
        centre = [a + (.75+.12*(-1)**i)*b + i*.48*c for a,b,c in zip(p, right, (x,y,z))]
        rows.append(data[10:15]+mark.pack(*centre, x,y,z,nx,ny,nz, [-2,1][i%2]))
    return gzip.compress(data[:6]+struct.pack("<i",len(rows))+b"".join(rows)+data[-4:])


if __name__ == "__main__":
    mars = "--mars" in sys.argv
    slot = "one-small-step-mars" if mars else FILE.parent.name
    path = FILE.parent.parent / slot / FILE.name
    original = path.read_bytes()
    fixture = trail(original, b"Mars" if mars else b"Luna")
    tag = "before" if "--before" in sys.argv else "after"
    if mars:
        tag = "mars-" + tag
    try:
        path.write_bytes(fixture)
        call("game.load", f"name={slot}")
        call("bridge.wait", "frames=45")
        assert call("steps.state")["count"] == 37
        call("ui.set", "visible=false")
        for distance, elevation in ((4, -69), (6, -32), (9, -69), (16, -69)):
            call("camera.orbit", "frame=Surface", f"elevation={elevation}", "azimuth=180",
                 f"distance={distance}", "fieldOfView=50")
            call("bridge.wait", "frames=15")
            subprocess.run(["dotnet",str(AGENT),"--mod","one-small-step","--instance","default",
                            "shot","--out",f".harness/zoom-{tag}-{distance}.png","--max-width","720"],cwd=ROOT,check=True)
    finally:
        path.write_bytes(original)
        call("game.load", f"name={slot}")
