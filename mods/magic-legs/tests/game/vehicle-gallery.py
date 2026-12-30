"""Render controlled terrain marks and joins on Luna after the save scenario."""
import gzip
import math
import struct
import subprocess
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
AGENT = ROOT / "harness/artifacts/bin/ksa-agent.dll"
SLOT = ROOT / ".harness/instances/default/saves/one-small-step-test"
FILE = SLOT / "magic-legs-marks.bin.gz"


def call(*args):
    cmd = ["dotnet",str(AGENT),"--mod","magic-legs","call",*args]
    return json.loads(subprocess.check_output(cmd,cwd=ROOT,text=True))["result"]


def fixture(original, chains, force):
    data = gzip.decompress(original)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    record = struct.Struct("<3d6fb")
    *centre, x, y, z, nx, ny, nz, _ = record.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    ahead = (x, y, z)
    marks = []

    def add(u, v, direction, tile, length):
        p = [a+(u+4)*b+v*c for a,b,c in zip(centre,right,ahead)]
        marks.append(b"\x04Luna" + record.pack(*p,*direction,nx,ny,nz,tile) + bytes([force,length]))

    if chains:
        for row in range(3):
            u, v = -1.92, .77*(1-row)
            for j in range(14):
                length = [68,79,76,72][j%4]
                angle = (.13*math.sin(j*.65) if row == 2 else 0)
                a, b = math.cos(angle), math.sin(angle)
                travel = length*.006-.168
                direction = [a*r+b*f for r,f in zip(right,ahead)]
                tile = 48+row*2+j%2+6*((j*7%11)%2)
                if row == 1:
                    tile = [60,57,64,61,56,65,62,51,50,63,64,57,60,65][j]
                add(u+a*travel/2, v+b*travel/2, direction, tile, length)
                u, v = u+a*travel, v+b*travel
        # Two pads outside the close crop set orientation and show scale in the wide view.
        add(-3,0,ahead,30,128)
        add(3,0,ahead,30,128)
    else:
        for i in range(18):
            add(.79*(i%6-2.5), .94*(1-i//6), ahead, 30+i, [128,142,168][i//6])
    return gzip.compress(struct.pack("<4sHi", b"MLM1", 1, len(marks))+b"".join(marks)+bytes(b^255 for b in b"MLM1"))


if __name__ == "__main__":
    original = FILE.read_bytes() if FILE.exists() else None
    seed = (SLOT / "one-small-step.bin.gz").read_bytes()
    try:
        # Close-up proof at near-full force, plus modest contacts at flight camera distance.
        for chains, name, fov, force, height, offset in (
            (False,"vehicle-gallery",64,235,2.5,0),
            (True,"joined-scrapes",55,235,2.5,0),
            (False,"lunar-impacts",50,138,7,6),
            (True,"lunar-scrapes",50,150,7,6),
        ):
            count, back = (44,0) if chains else (18,8)
            FILE.write_bytes(fixture(seed, chains, force))
            call("game.load", "name=one-small-step-test")
            call("bridge.wait", "frames=30")
            call("ui.set", "visible=false")
            call("steps.settings", "clear=true")  # hide EVA layer only in the disposable preview
            assert call("marks.state")["count"] == count
            call("marks.inspect", f"back={back}", f"through={back+1}", f"fov={fov}",
                 f"height={height}", f"offset={offset}")
            call("bridge.wait", "frames=15")
            assert call("marks.state")["submitted"] == count
            subprocess.run(["dotnet",str(AGENT),"--mod","magic-legs","shot","--out",f".harness/{name}.png"],
                           cwd=ROOT,check=True)
    finally:
        if original is None:
            FILE.unlink(missing_ok=True)
        else:
            FILE.write_bytes(original)
        call("game.load", "name=one-small-step-test")
