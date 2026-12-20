"""Exercise native Moon Buggy launches on every solid stock body, one at a time.

Run from any directory. The dedicated OutOfOptions instance must already be running.
Reports, inventory and generated harness scenarios are saved under --out; reruns
retry red or interrupted bodies and keep their earlier attempts for comparison.
"""

import argparse
import json
import math
from pathlib import Path
import subprocess
import time
import xml.etree.ElementTree as ET

from scenario_steps import call, expect, wait


REPO = Path(__file__).resolve().parents[4]
CLI = REPO / "harness/artifacts/bin/ksa-agent.dll"
STOCK = REPO.parent / "ksa-game-assemblies/current/Content/Core/SolSystem.xml"
VEHICLE = "TerrainBuggy"
DESIGNS = {"MoonBuggy": 18, "DuneRunner": 19}


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def command(instance, *args):
    return ["dotnet", str(CLI), "--mod", "ooo-rovers-core", "--instance", instance, *args]


def agent(instance, *args):
    process = subprocess.run(command(instance, *args),
                             cwd=REPO, stdout=subprocess.PIPE, text=True, encoding="utf-8")
    try:
        return json.loads(process.stdout)
    except ValueError as error:
        raise RuntimeError(f"ksa-agent {args[0]} exited {process.returncode}: {process.stdout}") from error


def bridge(instance, method, **params):
    response = agent(instance, "call", method, "--params", json.dumps(params), "--timeout-ms", "90000")
    if not response.get("ok"):
        raise RuntimeError(f"{method}: {response.get('error')}")
    return response.get("result")


def durations(gravity):
    # A 0.5 m fall requires sqrt(1/g) seconds; allow for bounce and settling.
    # Drive towards a measurable displacement even at Pan's ~0.0015 m/s².
    return (max(4, min(240, 2 * math.sqrt(1 / gravity))),
            max(4, min(150, 2 * math.sqrt(0.4 / gravity))))


def state(label):
    return call("rover.state", {"id": VEHICLE}, save=label)


def course(leg, label, seconds):
    return [call("rover.course", {"id": VEHICLE, "legs": [{**leg, "seconds": seconds}],
                                  "sample": 0.5, "maxSeconds": seconds + 5}, timeout=120000),
            call("rover.trace", save=label)]


def checks(label, parts):
    prefix = f"{label}.rovers.0"
    return [expect(f"{label}.count", equals=1), expect(f"{prefix}.parts", equals=parts),
            expect(f"{prefix}.crewKg", min=50), expect(f"{prefix}.wheels", equals=4),
            expect(f"{prefix}.driven", equals=4), expect(f"{prefix}.faults", equals=0),
            expect(f"{prefix}.solverFailures", equals=0), expect(f"{prefix}.fallbacks", equals=0),
            expect(f"{prefix}.nativeHandoffRejections", equals=0), expect(f"{prefix}.drive.nativeRecoveries", equals=0),
            expect(f"{prefix}.drive.controlFaults", equals=0), expect(f"{prefix}.drive.wheelsTouching", min=3),
            expect(f"{prefix}.onWheels", equals=True), expect(f"{prefix}.controllable", equals=True),
            expect(f"{prefix}.takesKeys", equals=True)]


def scenario(body, placement=False, stress=False, design="MoonBuggy"):
    site = {k: body["site"][k] for k in ("latitude", "longitude")}
    gravity = body["gravity"]
    settle, drive = durations(gravity)
    args = {"id": VEHICLE, "body": body["id"], **site}
    parts = DESIGNS[design]
    spawn = args if not placement else {"id": VEHICLE, "body": "Earth", "latitude": 20, "longitude": 0}
    steps = [call("time.set", {"speed": 1}), call("vehicle.spawn", {**spawn, "save": design, "replace": True,
             "clearSite": True}, save="spawn"), expect("spawn.parts", equals=parts),
             expect("spawn.parent", equals=spawn["body"]),
             call("rover.seats", {"id": VEHICLE, "kitten": "auto"}, save="crew"), wait(frames=3), state("initial")]
    if placement:
        # A fresh craft isolates surface physics after a failed native launch. A small tangential speed (the energy of
        # a half-millimetre fall, at most 1 cm/s) avoids the game's zero-velocity conic singularity on a nonrotating body.
        place_speed = min(0.01, math.sqrt(0.001 * gravity))
        steps += [call("rover.place", {**args, "heading": 0, "clearance": 0.01, "speed": place_speed}), wait(frames=3)]
    steps += [call("time.set", {"speed": 8 if gravity < 0.0005 else 3})]
    steps += course({"brake": 1}, "settle", settle)
    steps += [expect("settle.maxTilt", max=30), expect("settle.maxWheelsTouching", min=3),
              expect("settle.timedOut", equals=False), state("standing"), *checks("standing", parts)]
    # A speed with the energy of falling 12.5 cm in the body's gravity. On small moons this avoids braking from
    # a speed that could physically tip the rover, while retaining the original throttle stress course on request.
    target_speed = math.sqrt(0.25 * gravity)
    steps += course({"throttle": 0.25} if stress else {"targetSpeed": target_speed}, "drive", drive)
    # Expect at least the displacement from 5% of gravity, with a 5 mm measurement floor, capped at a quarter metre.
    # Low gravity therefore has a correspondingly small target instead of Earth-like acceleration.
    movement = max(0.005, min(0.25, 0.025 * gravity * drive**2))
    steps += [expect("drive.distance", min=movement), expect("drive.offset", min=movement),
              expect("drive.solved", min=1), expect("drive.maxWheelsTouching", min=3), expect("drive.maxTilt", max=30),
              expect("drive.fallbacks", equals=0), expect("drive.nativeRecoveries", equals=0),
              expect("drive.partsAfter", equals=parts), expect("drive.timedOut", equals=False), state("powered")]
    brake_seconds = 2 * drive if not stress and gravity < 0.1 else max(3, drive)
    steps += course({"brake": 1}, "brake", brake_seconds)
    steps += [state("stopped"), *checks("stopped", parts), expect("brake.timedOut", equals=False),
              expect("brake.maxTilt", max=30), expect("brake.fallbacks", equals=0),
              call("vehicle.info", {"id": VEHICLE}, save="final"), expect("final.parent", equals=body["id"]),
              expect("final.parts", equals=parts), call("time.set", {"speed": 0})]
    return {"name": f"terrain-{body['id']}-{'placed' if placement else 'native'}-{'stress' if stress else 'set-speed'}",
            "description": "Stand, drive and brake a crewed rover with vehicle damage enabled.", "steps": steps}


def native_error(log):
    for line in log.splitlines():
        if b"Update task failed for vehicle(s):" in line and VEHICLE.encode() in line:
            return line.decode("utf-8", errors="replace")
    return None


def run_guarded(instance, scenario_path, folder, log_path):
    """Stop the isolated game on its first native vehicle-update error. The native stack and partial test stay on disk."""
    output = folder / "runner.json"
    with log_path.open("rb") as game_log, output.open("wb") as stream:
        start = game_log.seek(0, 2)
        process = subprocess.Popen(command(instance, "run", str(scenario_path), "--out", str(folder), "--continue-on-error"),
                                   cwd=REPO, stdout=stream)
        log = bytearray()
        error = None
        while process.poll() is None:
            log.extend(game_log.read())
            error = native_error(log)
            if error:
                process.terminate()
                process.wait()
                break
            time.sleep(0.05)
        log.extend(game_log.read())
        error = error or native_error(log)
        if error:
            # Pause first so the worker stops repeating an invalid orbital update while the game quits.
            try:
                pause = agent(instance, "call", "time.set", "speed=0", "--timeout-ms", "1000")
            except RuntimeError as problem:
                pause = {"ok": False, "error": str(problem)}
            try:
                stopped = agent(instance, "stop")
            except RuntimeError as problem:
                stopped = {"ok": False, "error": str(problem)}
            game_log.seek(start)
            (folder / "native.log").write_bytes(game_log.read())
            return {"ok": False, "nativeError": error, "nativeLog": str(folder / "native.log"),
                    "halted": True, "stoppedInstance": stopped.get("ok", False), "pauseResult": pause, "stopResult": stopped}
        (folder / "native.log").write_bytes(log)
    try:
        return read(output)
    except ValueError as error:
        raise RuntimeError(f"scenario runner exited {process.returncode}: see {output}") from error


def run(instance, body, folder, placement=False, check=False, stress=False, design="MoonBuggy", log_path=None):
    path = folder / "scenario.json"
    write(path, scenario(body, placement, stress, design))
    if check:
        return agent(instance, "run", str(path), "--check")
    result = run_guarded(instance, path, folder, log_path)
    # The harness can compare literal limits; this relative check needs the measured pre-brake speed.
    saved = result.get("saved", {})
    try:
        before = abs(saved["powered"]["rovers"][0]["drive"]["speed"])
        stopped = saved["stopped"]["rovers"][0]["drive"]
        snapshot = stopped["velocity"]
        native = saved["final"]["surfaceSpeed"]
        on_rails = stopped["onRails"] and saved["final"]["onRails"] and saved["final"]["situation"] == "Landed"
        # On rails the solver snapshot is the velocity just before native parking. Read the parked body itself.
        after = native if on_rails else snapshot
        # 3 mm/s allows the snapshot's rounding and resting suspension motion on the lowest-gravity bodies.
        limit = max(0.003, min(0.2, before * 0.6 + 0.003))
        braking = math.isfinite(after) and after <= limit
    except (KeyError, IndexError, TypeError):
        before = after = limit = snapshot = native = None
        on_rails = False
        braking = False
    result["braking"] = {"passed": braking, "before": before, "after": after, "limit": limit,
                         "onRails": on_rails, "snapshot": snapshot, "native": native}
    result["ok"] = result.get("ok", False) and braking
    write(folder / "acceptance.json", result)
    return result


def cleanup(instance):
    bridge(instance, "time.set", speed=0)
    # A native orbit error can leave no vehicle to release. Check for one before using the seat controls.
    response = agent(instance, "call", "vehicle.info", f"id={VEHICLE}")
    if response.get("ok"):
        bridge(instance, "rover.seats", id=VEHICLE, kitten="")
        bridge(instance, "vehicle.destroy", id=VEHICLE)
    bridge(instance, "time.set", speed=1)


def outside_native_soi(body, result):
    saved = result.get("saved", {})
    spawn = saved.get("spawn", {}).get("parent")
    final = saved.get("final", {}).get("parent")
    inside = (body.get("nativeLaunch") or {}).get("insideSoi")
    return inside is False and spawn == body["id"] and final is not None and final != spawn


def native_orbit_unsupported(body, result):
    launch = body.get("nativeLaunch") or {}
    return (launch.get("finiteElements") is False or
            any("Cannot construct a UniverseTime from NaN" in (step.get("message") or "")
                for step in result.get("steps", [])))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--instance", default="ooo-rovers-core-terrain")
    parser.add_argument("--out", type=Path, default=REPO / ".harness/out/ooo-rovers-core-terrain")
    parser.add_argument("--body", action="append", help="Select a named body (repeatable); by default every body is covered")
    parser.add_argument("--check", action="store_true", help="Validate the generated scenarios offline using an existing inventory.json")
    parser.add_argument("--stress", action="store_true", help="Original quarter-throttle course; default is gravity-relative set speed")
    parser.add_argument("--diagnostics-only", action="store_true", help="Repeat fresh-craft placement diagnostics for previously failed native results")
    parser.add_argument("--design", choices=DESIGNS, default="MoonBuggy", help="Alternate crewed design for a targeted body")
    parser.add_argument("--high-site", action="store_true", help="Use the surveyed high terrain site on Venus")
    args = parser.parse_args()
    out = args.out.resolve()
    inventory_path = out / "inventory.json"
    if args.check:
        inventory = read(inventory_path)
        log_path = None
    else:
        inventory = bridge(args.instance, "rover.bodies")
        write(inventory_path, inventory)
        bridge(args.instance, "vehicle.protect", enabled=False, clear=True)
        bridge(args.instance, "rover.debugViews", on=False)
        bridge(args.instance, "vehicle.saves", refresh=True)
        cleanup(args.instance)
        log_path = Path(agent(args.instance, "paths")["files"]["stdoutLog"])
    if inventory["system"] != "Sol":
        raise RuntimeError(f"expected stock Sol system, got {inventory['system']}")
    expected = {node.attrib["Ref"] for node in ET.parse(STOCK).findall(".//System/Bodies/Body")}
    actual = {body["id"] for body in inventory["bodies"]}
    if expected != actual:
        raise RuntimeError(f"mismatch: missing {sorted(expected - actual)}, extra {sorted(actual - expected)}")
    if args.body and not set(args.body) <= actual:
        raise RuntimeError(f"unknown body: {sorted(set(args.body) - actual)}")
    if (args.design != "MoonBuggy" or args.high_site) and (not args.body or len(args.body) != 1):
        raise RuntimeError("an alternate site or design requires exactly one selected body")
    existing_path = out / "matrix.json"
    matrix_path = out / ("matrix-check.json" if args.check else "matrix.json")
    existing = read(existing_path) if existing_path.exists() else {}
    matrix = {body["id"]: existing.get(body["id"], {"status": "pending"}) for body in inventory["bodies"]}
    # Reproduce the reported Pan failure first, then test the rest of the stock inventory.
    for body in sorted(inventory["bodies"], key=lambda b: (b["id"] != "Pan", -b.get("gravity", 0), b["id"])):
        name = body["id"]
        if body.get("excluded"):
            matrix[name] = {"status": "excluded", "reason": body["excluded"], "nativeLaunch": body.get("nativeLaunch")}
            continue
        previous = sorted((out / name).glob("*/native/acceptance.json"))
        previous_result = read(previous[-1]) if previous else {}
        if not args.check and (previous and outside_native_soi(body, previous_result) or
                               body.get("sphereOfInfluence") is not None and body["sphereOfInfluence"] <= 0):
            matrix[name] = {"status": "excluded", "reason": "native launch leaves the body's sphere of influence",
                            "report": str(previous[-1]) if previous else None, "nativeLaunch": body.get("nativeLaunch")}
            continue
        if previous and previous_result.get("ok") and not args.check:
            matrix[name] = {"status": "passed", "report": str(previous[-1])}
            continue
        if (args.body and name not in args.body) or (args.diagnostics_only and not previous):
            matrix[name] = existing.get(name, {"status": "pending"})
            continue
        if not args.check and not args.diagnostics_only and native_orbit_unsupported(body, previous_result):
            matrix[name] = {**matrix[name], "status": "failed", "reason": "native surface orbit initializer failed",
                            "nativeLaunch": body.get("nativeLaunch"),
                            "report": str(previous[-1]) if previous else None}
            continue
        if args.high_site or (name == "Venus" and not args.stress and body.get("highSite")):
            body = {**body, "site": body.get("highSite")}
        if not body.get("site"):
            matrix[name] = {"status": "failed", "reason": "no finite dry launch site in terrain survey"}
            continue
        folder = (out / "check" / name if args.check else
                  out / name / f"{len(list((out / name).glob('[0-9][0-9][0-9]')))+1:03}")
        print(f"{name}: gravity {body['gravity']:.5g}, site {body['site']}", flush=True)
        if args.check:
            result = run(args.instance, body, folder / "native", check=True, stress=args.stress, design=args.design)
            diagnostic = run(args.instance, body, folder / "placed", placement=True, check=True, stress=args.stress, design=args.design)
            matrix[name] = {"status": "checked" if result.get("ok") and diagnostic.get("ok") else "failed"}
            continue
        stopped = False
        try:
            if args.diagnostics_only:
                result = previous_result
                matrix[name] = {"status": "failed", "report": str(previous[-1])}
            else:
                result = run(args.instance, body, folder / "native", stress=args.stress, design=args.design, log_path=log_path)
                stopped = result.get("halted", False)
                matrix[name] = {"status": "passed" if result.get("ok") else "failed",
                                "report": str(folder / "native/acceptance.json")}
            if not result.get("ok"):
                if stopped:
                    matrix[name]["reason"] = "native vehicle update failed; game stopped"
                elif outside_native_soi(body, result):
                    matrix[name]["status"] = "excluded"
                    matrix[name]["reason"] = "native launch leaves the body's sphere of influence"
                elif native_orbit_unsupported(body, result) and not args.diagnostics_only:
                    matrix[name]["reason"] = "native surface orbit initializer failed"
                else:
                    cleanup(args.instance)
                    diagnostic = run(args.instance, body, folder / "placed", placement=True, stress=args.stress,
                                     design=args.design, log_path=log_path)
                    stopped = diagnostic.get("halted", False)
                    matrix[name]["placementDiagnostic"] = diagnostic.get("ok")
                    matrix[name]["placementReport"] = str(folder / "placed/acceptance.json")
        except RuntimeError as error:
            matrix[name] = {"status": "failed", "reason": str(error)}
        finally:
            # Return the volunteer to the roster before destroying the isolated test vehicle.
            if not stopped:
                try:
                    cleanup(args.instance)
                except RuntimeError as error:
                    matrix[name]["cleanup"] = str(error)
        print(f"{name}: {matrix[name]}", flush=True)
        write(matrix_path, matrix)
        if stopped:
            break
    write(matrix_path, matrix)
    selected = set(args.body or matrix.keys())
    return int(any(row["status"] == "failed" for name, row in matrix.items() if name in selected))


if __name__ == "__main__":
    raise SystemExit(main())
