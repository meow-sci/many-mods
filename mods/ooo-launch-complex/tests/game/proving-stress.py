"""Run from the Many Mods root. See docs/game-tests.md for profiles, cases and interpretation."""
import argparse
from datetime import datetime
import json
import math
from pathlib import Path
import re
import shutil
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "ooo-rovers-core/tests/game"))
from scenario_steps import call, expect, wait

SITE = "Jazzy Rover Proving Grounds"
LANES = [
    # Inner spur slab, north straight whoops, west hill climb. Metres east/north of the pad, heading from north.
    (-270.075, -332.479, 266.4833), (-287, -303, 280), (-366, -333, 90),
]
TRIO = ["MoonBuggy", "Hauler", "DuneRunner"]
APPROACH = [(-253, -286, 270), (-263, -286, 90), (-258, -286, 90)]
PUSH_TESTS = ("parked", "pinched")
APPROACH_TESTS = ("contact", *PUSH_TESTS)
CASES = {
    "solo": (["Hauler"], [LANES[1]]),
    "plank": (["Plank"], [LANES[1]]),
    "restart": (["Hauler"], [(-287.4, -301.2, 280)]),
    "pair": (TRIO[:2], LANES[:2]),
    "trio": (TRIO, LANES),
    # The small Scout wheels stop against the slab. Keep that lane for the tank's large mesh wheels.
    "alternates": (["TankCrawler", "Scout", "Surveyor"], LANES),
    "scout-slab": (["Scout", "Surveyor", "TankCrawler"], LANES),
    "convoy": (TRIO, [(-253, -286, 180), (-263, -286, 180), (-258, -286, 180)]),
    # Two approaching one another at the launch apron. The parked third rover stands in the middle.
    "contact": (TRIO, APPROACH),
    "pinched": (TRIO, APPROACH),
    # Offset Moon Buggy laterally, so it passes instead of opposing Hauler's push.
    "parked": (TRIO, [(-253, -291, 270), *APPROACH[1:]]),
    # This can break craft on the field's large rocks. Treat part loss as a failure and inspect the last good step.
    "impact": (TRIO, [(-270.075, -332.479 + 20.012 * i, 266.4833) for i in range(3)]),
}


def stage(vid, lane):
    x, y, heading = lane
    # Local projection around the measured spawn, accurate to centimetres across the test lanes.
    return call("rover.place", dict(id=vid, body="Earth", latitude=round(28.67171794 + (y + 286) / 111192, 11),
                                    longitude=round(-80.72294448 + (x + 258) / 97557, 11), heading=heading))


def launch(i, design, lane, vid):
    # The two stock roots lie on their sides (vehicle.xml rotates each 90 degrees about Y).
    axes = f"landed{i}.axesUp."
    upright = {"TankCrawler": expect(axes + "2", max=-0.98), "Plank": expect(axes + "2", min=0.98)}
    return [
        call("complex.editor", {"open": True, "location": SITE}),
        call("rover.window", {"load": design}, f"design{i}"),
        expect(f"design{i}.message", equals=f"Loaded {design}."),
        call("complex.editor", {"launch": True}), wait(frames=10), call("complex.editor", {"confirm": True}),
        wait(frames=83), call("complex.editor", save=f"launch{i}"),
        expect(f"launch{i}.open", equals=False), expect(f"launch{i}.launched", exists=True),
        call("vehicle.info", {"id": vid}, f"parts{i}"), call("complex.where", {"vehicle": vid}, f"landed{i}"),
        expect(f"landed{i}.pos.0", min=-259, max=-257), expect(f"landed{i}.pos.1", min=-287, max=-285),
        upright.get(design, expect(axes + "0", min=0.98)),
        stage(vid, lane), wait(frames=15), call("complex.where", {"vehicle": vid}, f"start{i}"),
    ]


def legs(case, i, push):
    if case == "convoy":
        return [{"throttle": 0.14, "seconds": 4, "metres": 3}, {"brake": 1, "seconds": 1.5},
                {"throttle": -0.14, "seconds": 4, "metres": 3}, {"brake": 1, "seconds": 1.5}]
    if case == "restart":
        return [{"throttle": 0.22, "seconds": 1}, {"brake": 1, "seconds": 1.5},
                {"throttle": -0.22, "seconds": 1}, {"brake": 1, "seconds": 1.5}]
    if case in APPROACH_TESTS:
        return [{"throttle": push if i == 1 else 0.09, "seconds": 4}, {"brake": 1, "seconds": 1},
                {"throttle": -0.1, "seconds": 2}, {"brake": 1, "seconds": 1.5}]
    if case == "impact":
        return [{"throttle": 0.38 if i == 2 else 0.4, "seconds": 12}, {"brake": 1, "seconds": 1.5}]
    return [{"throttle": 0.22, "seconds": 9, "metres": 18}, {"brake": 1, "seconds": 1.5},
            {"throttle": -0.22, "seconds": 10, "metres": 18}, {"brake": 1, "seconds": 1.5}]


def scenario(case, cycles, native, no_collide=False, contacts=False, push=0.09):
    designs, lanes = CASES[case]
    ids = ["${launch%d.launched}" % i for i in range(len(designs))]
    steps = [call("bridge.rescan"), call("editor.exit", optional=True), call("time.set", {"speed": 1}),
             call("rover.debugViews", {"on": False}), call("complex.carts", {"do": "reset"}), wait(frames=5),
             call("rover.clear", {"keep": []}),
             call("complex.visit", {"place": "vab-floor"}), wait(frames=60)]
    if native:
        steps.append(call("rover.nativeTrace", {"start": True}))
    if contacts:
        steps += [call("rover.contactTrace", {"start": True}, "capture"), expect("capture.installed", equals=True)]
    for i, design in enumerate(designs):
        steps.extend(launch(i, design, lanes[i], ids[i]))
    drivers = ids[:2] if case in APPROACH_TESTS else ids
    if no_collide:
        steps.append(call("complex.physics", {"collide": False}, "collisionControl"))
    # Bound the largest three-driver reply below the bridge's 4 MiB limit.
    sample = 1 if cycles > 30 else 0.5 if cycles > 4 else 0.2
    steps += [
        call("complex.carts", save="before"), expect("before.vehicles", equals=3),
        call("vehicle.control", {"id": ids[min(1, len(ids) - 1)]}),
    ]
    if case in PUSH_TESTS:
        steps += [wait(frames=150), call("rover.state", {"id": ids[2]}, "target"),
                  expect("target.rovers.0.drive.onRails", equals=True),
                  call("complex.where", {"vehicle": ids[2]}, "targetStart")]
    steps += [
        call("bridge.pacing", {"fps": 0, "idleFps": 30}),
        call("rover.state", save="initial"),
        call("rover.fleet", {"drivers": [dict(id=vid, legs=legs(case, i, push) * cycles) for i, vid in enumerate(drivers)],
                             "maxSeconds": 24 * cycles + 2, "sample": sample, "progress": True},
             timeout=45000 * cycles + 30000),
        call("rover.trace", save="run"),
    ]
    if native:
        steps.append(call("rover.nativeTrace", {"stop": True, "tail": 24}, "native"))
    if contacts:
        steps.append(call("rover.contactTrace", {"stop": True, "tail": 12}, "contacts"))
    else:
        steps.append(call("rover.contactTrace", {"tail": 0}, "contacts"))
    steps += [
        call("ui.popups", save="popups"), call("time.get", save="clock"),
        call("bridge.pacing", {"fps": 30}), wait(frames=70),
        call("rover.state", save="final"), call("complex.carts", save="after"),
        expect("run.done", equals=True), expect("clock.paused", equals=False),
        expect("popups.open.0", exists=False), expect("after.vehicles", equals=3), expect("final.faults.0", exists=False),
        expect("contacts.guardInstalled", equals=True),
        expect("run.movingTogetherSeconds", min=0.5 * cycles),
    ]
    if native:
        steps += [expect("native.faulted", equals=False), expect("native.errors", equals=0)]
    if contacts:
        steps += [expect("contacts.faulted", equals=False), expect("contacts.errors", equals=0)]
    if case in PUSH_TESTS:
        steps.append(call("complex.where", {"vehicle": ids[2]}, "targetEnd"))
    if case in (*APPROACH_TESTS, "convoy"):
        steps.append(expect("run.sameBubbleSeconds", min=0.1 * cycles))
    if case in ("pair", "trio") and not no_collide:
        steps.append(expect("run.drivers.0.wheelOnRockSteps", min=1))
    for i, vid in enumerate(ids):
        steps += [call("vehicle.info", {"id": vid}, f"end{i}"), expect(f"end{i}.parts", equals="${parts%d.parts}" % i)]
        if i < len(drivers):
            path = f"run.drivers.{i}."
            minimum = 1 if case in APPROACH_TESTS else {"restart": 1, "convoy": 4}.get(case, 12)
            steps += [expect(path + "distance", min=minimum * cycles),
                      expect(path + "solved", min=1), expect(path + "fallbacks", equals=0),
                      expect(path + "nativeRecoveries", equals=0), expect(path + "partsAfter", equals="${parts%d.parts}" % i)]
    return {"name": "proving-fleet" if case == "trio" else "proving-fleet-" + case, "description": "Launch " + ", ".join(designs) +
            " at the proving grounds. Drive together with all three plaza carts present and check for faults or damage.", "steps": steps}


def summarize(folder, case, cycles):
    report = folder / "report.json"
    data = json.loads(report.read_text(encoding="utf-8")) if report.exists() else {}
    saved = data.get("saved", {})
    run = saved.get("run", {})
    failures = [s for s in data.get("steps", []) if s["status"] == "failed"]
    result = {k: v for k, v in run.items() if k != "drivers"}
    result["drivers"] = [{k: v for k, v in d.items() if k != "trace"} for d in run.get("drivers", [])]
    initial = {r["vehicle"]: r for r in saved.get("initial", {}).get("rovers", [])}
    final = {r["vehicle"]: r for r in saved.get("final", {}).get("rovers", [])}
    carts = [name for name in initial if name.startswith("Golf Cart ")]
    result["parkedCarts"] = sum(name in final and final[name]["drive"]["onRails"] for name in carts)
    result["cartSteps"] = sum(final[name]["solved"] - initial[name]["solved"] for name in carts if name in final)
    result["peakBubbleSize"] = max((point.get("bubbleVehicles") or 0
                                    for driver in run.get("drivers", []) for point in driver["trace"]), default=0)
    if failures:
        result["firstFailedStep"] = failures[0]
    for key in ("native", "contacts"):
        if key in saved:
            result[key] = {k: v for k, v in saved[key].items() if k != "tail"}
    log = folder / "stdout.log"
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.exists() else []
    fault = re.compile(r"NaN kinematic|Update task failed|AccessViolationException|Unhandled exception|paused after .*physics", re.I)
    hits = [i for i, line in enumerate(lines) if fault.search(line)]
    if hits:
        i = hits[0]
        result["firstLogFault"] = lines[max(0, i-8):i+16]
    status = folder / "status.json"
    result["gameState"] = json.loads(status.read_text(encoding="utf-8")).get("state") if status.exists() and status.stat().st_size else None
    checks = []
    if case in (*APPROACH_TESTS, "convoy"):
        # Inclusion-exclusion gives a lower bound without correlating individual frames.
        overlap = run.get("movingTogetherSeconds", 0) + run.get("sameBubbleSeconds", 0) - run.get("seconds", 0)
        result["sharedMovingMinSeconds"] = max(0, round(overlap, 3))
        if result["sharedMovingMinSeconds"] < round(0.1 * cycles, 1):
            checks.append("drivers moved together in one bubble for less than 0.1 s per cycle")
    if case in PUSH_TESTS and "targetEnd" in saved:
        target = saved["target"]["rovers"][0]
        after = final.get(target["vehicle"])
        result["targetSteps"] = after["solved"] - target["solved"] if after else 0
        result["targetShiftMetres"] = round(math.dist(saved["targetEnd"]["pos"][:2], saved["targetStart"]["pos"][:2]), 3)
        if result["targetSteps"] <= 0:
            checks.append("parked target did not resume solving")
        if result["targetShiftMetres"] < 0.1:
            checks.append(f"parked target moved {result['targetShiftMetres']} m, below 0.1 m")
    result["failedChecks"] = checks
    result["ok"] = bool(data.get("ok") and run.get("done") and result["gameState"] == "ready" and not hits and not checks)
    guard = saved.get("contacts", {})
    result["clean"] = bool(result["ok"] and guard.get("guardInstalled") and guard.get("rejectedManifolds") == 0
                           and guard.get("rejectedContacts") == 0 and not run.get("cachedImpulseRejections")
                           and not any(r.get("nativeHandoffRejections") for r in final.values()))
    (folder / "summary.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(f"{folder}: passed={result['ok']} clean={result['clean']} failure={run.get('failure')} checks={checks} "
          f"moving={run.get('movingTogetherSeconds')} s shared={run.get('sameBubbleSeconds')} s "
          f"rejected={guard.get('rejectedManifolds')} manifolds/{guard.get('rejectedContacts')} contacts")
    for d in result["drivers"]:
        print(f"  {d['vehicle']}: {d['distance']} m, {d['partsBefore']} -> {d['partsAfter']} parts, "
              f"{d['solved']} steps, {d['fallbacks']} fallbacks, {d['allStepMicrosMean']} us mean")
    return result["clean"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case", choices=CASES)
    parser.add_argument("--instance", default="ooo-launch-complex-rover-stress")
    parser.add_argument("--cycles", default=1, type=int, help="repeat the drive in one session, without repositioning")
    parser.add_argument("--push", type=float, default=0.09, help="Hauler throttle during contact, parked or pinched")
    parser.add_argument("--native-trace", action="store_true", help="record the native step boundaries for diagnosis")
    parser.add_argument("--contact-trace", action="store_true", help="record Bepu solver contacts and impulses")
    parser.add_argument("--no-collide", action="store_true", help="diagnostic control without the complex's static colliders")
    parser.add_argument("--check", action="store_true", help="validate the generated scenario without launching KSA")
    parser.add_argument("--no-deploy", action="store_true", help="use the build already in the isolated instance")
    args = parser.parse_args()
    if not 1 <= args.cycles <= 60:
        parser.error("--cycles must be between 1 and 60")
    if not 0 < args.push <= 1 or args.push != 0.09 and args.case not in APPROACH_TESTS:
        parser.error("--push requires contact, parked or pinched and throttle greater than 0 and at most 1")
    folder = Path(".harness/out") / datetime.now().strftime(f"proving-{args.case}-%Y%m%d-%H%M%S-%f")
    folder.mkdir(parents=True)
    script = folder / "scenario.json"
    case = scenario(args.case, args.cycles, args.native_trace, args.no_collide, args.contact_trace, args.push)
    script.write_text(json.dumps(case, indent=2), encoding="utf-8")
    cli = ["dotnet", "harness/artifacts/bin/ksa-agent.dll", "--mod", "ooo-rovers-core,ooo-launch-complex", "--instance", args.instance]
    print(folder, flush=True)
    if args.check:
        return subprocess.call([*cli, "run", script, "--check"])

    def agent(*argv):
        with (folder / (argv[0] + ".json")).open("wb") as output:
            return subprocess.call([*cli, *argv], stdout=output)

    deploy = [] if args.no_deploy else ["--deploy"]
    if agent("launch", "--profile", "perf", *deploy):
        return 1
    pid = json.loads((folder / "launch.json").read_text(encoding="utf-8"))["gamePid"]
    try:
        agent("run", script, "--out", folder)
        agent("status")
    finally:
        agent("stop")
        logs = Path(".harness/instances") / args.instance / "logs"
        for log in logs.glob(f"KittenSpaceAgency.*.{pid}*.log"):
            shutil.copy2(log, folder)
        shutil.copy2(Path(".harness/runs") / f"{args.instance}.stdout.log", folder / "stdout.log")
    return 0 if summarize(folder, args.case, args.cycles) else 1


if __name__ == "__main__":
    raise SystemExit(main())
