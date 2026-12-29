"""Run after save.json on the isolated default instance, with the game still running."""
import gzip
import json
from pathlib import Path
import struct
import subprocess

LIMIT = 8196
ROOT = Path(__file__).resolve().parents[4]
FILE = ROOT / ".harness/instances/default/saves/one-small-step-test/one-small-step.bin.gz"
AGENT = ROOT / "harness/artifacts/bin/ksa-agent.dll"


def call(*args):
    cmd = ["dotnet", str(AGENT), "--mod", "one-small-step", "--instance", "default", "call", *args]
    return json.loads(subprocess.check_output(cmd, cwd=ROOT, text=True))["result"]


def grid(seed):
    # Synthetic worst case. Use the real normal and forward, filling one tangent plane.
    data = gzip.decompress(seed)
    assert struct.unpack_from("<4sHiB4s", data) == (b"OSS1", 2, 3, 4, b"Luna")
    mark = struct.Struct("<3d6fb")
    *p, x, y, z, nx, ny, nz, tile = mark.unpack_from(data, 15)
    right = (y*nz-z*ny, z*nx-x*nz, x*ny-y*nx)
    output = bytearray(data[:6] + struct.pack("<i", LIMIT))
    for i in range(LIMIT):
        u, v = (i % 128 - 64)*.23, (i // 128 - 32)*.32
        centre = [a + u*b + v*c for a, b, c in zip(p, right, (x, y, z))]
        output.extend(b"\x04Luna")
        output.extend(mark.pack(*centre, x, y, z, nx, ny, nz, (i % 10 + 1)*(-1 if i % 2 else 1)))
    output.extend(data[-4:])
    return gzip.compress(output)


def measure():
    call("steps.settings", "retain=2048", "save=2048")
    limits = call("steps.settings", f"save={LIMIT}")
    assert limits["limit"] == limits["saveLimit"] == LIMIT
    call("game.load", "name=one-small-step-test")
    call("bridge.wait", "frames=30")
    assert call("steps.state")["count"] == LIMIT
    call("game.save", "name=one-small-step-capacity")
    assert call("steps.state")["save"] == "saved"
    call("steps.settings", "clear=true")
    call("game.load", "name=one-small-step-capacity")
    call("bridge.wait", "frames=30")
    restored = call("steps.state")
    assert restored["load"] == "loaded" and restored["count"] == LIMIT
    call("camera.orbit", "frame=Surface", "elevation=-87", "distance=50", "fieldOfView=50")
    call("bridge.wait", "frames=40")
    warm = call("steps.state")
    toggle = ("reflect.call", "path=KSA.ProfilerUi", "method=ToggleWindow")
    call(*toggle)
    try:
        for distance in (50, 250):
            call("camera.orbit", f"distance={distance}")
            call("bridge.frameTimes", "frames=360", "uncapped=true")
            state = call("steps.state")
            print(json.dumps(state))
            assert state["count"] == LIMIT and not state["fault"]
            assert state["uploadedBytes"] == warm["uploadedBytes"]
            assert state["ranges"] == (1 if distance == 50 else 0)
            assert state["submitted"] == (LIMIT if distance == 50 else 0)
            assert state["profiler"]["cpu"]["draw"]["allocBytesPerFrame"] == 0
        call("camera.orbit", "distance=50")
        call("bridge.wait", "frames=12")
        back = call("steps.state")
        assert back["submitted"] == LIMIT and back["uploadedBytes"] == warm["uploadedBytes"]
    finally:
        call(*toggle)


if __name__ == "__main__":
    original = FILE.read_bytes()
    fixture = grid(original)
    try:
        FILE.write_bytes(fixture)
        measure()
    finally:
        FILE.write_bytes(original)
        call("steps.settings", "retain=2048", "save=2048", "clear=true")
        call("game.load", "name=one-small-step-test")
