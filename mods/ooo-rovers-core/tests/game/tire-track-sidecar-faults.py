"""Exercise missing, corrupt and newer tire sidecars in fresh harness-only save fixtures.

Run on a live standalone instance after tire-tracks-save. The source save is only loaded.
Every fixture has a unique name and its returned folder must be inside the selected
harness instance's save directory before this script changes its tire sidecar.
"""

import argparse
from datetime import datetime
import gzip
import hashlib
import json
from pathlib import Path
import struct
import subprocess
import uuid


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--instance", required=True)
    parser.add_argument("--source", default="ooo-rovers-core-tracks-8192")
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    instances = Path(".harness/instances").resolve()
    instance = (instances / args.instance).resolve()
    if instance.parent != instances or not instance.is_dir():
        raise ValueError("select a dedicated existing harness instance by name")
    save_root = (instance / "saves").resolve()
    cli = ["dotnet", "harness/artifacts/bin/ksa-agent.dll", "--instance", args.instance]
    out = args.out or Path(".harness/out") / datetime.now().strftime("tire-track-sidecar-faults-%Y%m%d-%H%M%S")
    out.mkdir(parents=True, exist_ok=True)
    prefix = "ooo-rovers-core-track-check-" + uuid.uuid4().hex[:12]
    report = {"instance": args.instance, "source": args.source, "checks": {}, "ok": False}

    def call(method, params=None, timeout=30000):
        result = subprocess.run(
            [*cli, "call", method, "--params", json.dumps(params or {}), "--timeout-ms", str(timeout)],
            capture_output=True, text=True, encoding="utf-8",
        )
        data = json.loads(result.stdout)
        if result.returncode or not data.get("ok"):
            raise RuntimeError(f"{method}: {data.get('error', result.stderr)}")
        return data["result"]

    def load(name):
        call("game.load", {"name": name}, 180000)
        call("time.set", {"speed": 0})
        return call("rover.tireTracks")

    def fixture(kind):
        source = load(args.source)
        assert source["retained"] == 512, source
        name = f"{prefix}-{kind}"
        saved = call("game.save", {"name": name})
        folder = Path(saved["folder"]).resolve()
        if folder.parent != save_root or folder.name != name:
            raise RuntimeError(f"refusing to edit unexpected save folder {folder}")
        path = (folder / "ooo-rovers-core-tracks.bin.gz").resolve()
        if path.parent != folder:
            raise RuntimeError(f"refusing to edit unexpected sidecar {path}")
        assert call("rover.tireTracks")["persistence"]["savedMarks"] == 512
        return name, path

    try:
        call("rover.tireTracks", {"count": 512})

        name, path = fixture("corrupt")
        path.write_bytes(path.read_bytes()[:-1])
        loaded = load(name)
        assert loaded["retained"] == 0 and loaded["persistence"]["lastLoadStatus"] == "invalid", loaded
        report["checks"]["truncated"] = loaded["persistence"]

        name, path = fixture("missing")
        path.unlink()
        loaded = load(name)
        assert loaded["retained"] == 0 and loaded["persistence"]["lastLoadStatus"] == "missing", loaded
        report["checks"]["missing"] = loaded["persistence"]

        name, path = fixture("future")
        uncompressed = bytearray(gzip.decompress(path.read_bytes()))
        magic, version = struct.unpack_from("<IH", uncompressed)
        assert magic == 0x4B52545A and version == 1
        struct.pack_into("<H", uncompressed, 4, version + 1)
        future = gzip.compress(uncompressed, compresslevel=1, mtime=0)
        path.write_bytes(future)
        before = hashlib.sha256(future).hexdigest()
        loaded = load(name)
        assert loaded["retained"] == 0 and loaded["persistence"]["lastLoadStatus"] == "unsupportedVersion", loaded
        call("game.save", {"name": name})
        saved = call("rover.tireTracks")["persistence"]
        assert saved["lastSaveStatus"] == "preservedNewer", saved
        after = hashlib.sha256(path.read_bytes()).hexdigest()
        assert before == after, "newer sidecar changed during native save overwrite"
        report["checks"]["newer"] = {"load": loaded["persistence"], "save": saved, "sha256": before}
        restored = load(args.source)
        assert restored["retained"] == 512 and restored["fault"] is None, restored
        report["ok"] = True
    finally:
        (out / "report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
        print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
