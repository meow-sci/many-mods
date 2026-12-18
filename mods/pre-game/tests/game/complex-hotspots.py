"""Check and rank a complex-hotspots shot folder, optionally against a second run."""
import argparse
from collections import Counter
import json
from pathlib import Path
import re
from statistics import mean
import subprocess


def read(folder):
    manifest = json.loads((folder / "shots.json").read_text(encoding="utf-8-sig"))
    if manifest["failed"] or manifest["skipped"] or not manifest["pictures"]:
        raise ValueError(f"{folder}: incomplete capture")
    layers = manifest["name"] == "complex-hotspot-layers"
    views = {}
    totals = {} if layers else {(group, load): Counter() for group in ("Models", "Zones") for load in ("Camera", "Shadows")}
    for shot in manifest["shots"]:
        if not shot.get("path"):
            continue
        name = shot["name"]
        r = shot["record"]
        drawing, diag = r["drawing"], r["diag"]
        scene = diag["scene"]
        gpu = [r["gpuA"], r["gpuB"]]
        wall = [r["wallA"], r["wallB"]]
        if (drawing["problem"] or drawing["missingObjects"] or drawing["shadows"]["problem"]
                or not drawing["shadows"]["cascadeCulling"] or not drawing["siteCamera"]
                or r["sun"]["running"] or diag["speed"] != 0 or not diag["blendedTiming"] or not diag["gpuFrames"]):
            raise ValueError(f"{folder}/{name}: check the renderer, shadow, camera and clock diagnostics")
        if (shot["width"], shot["height"]) != (1920, 1080):
            raise ValueError(f"{folder}/{name}: expected the 1920x1080 perf profile")
        if (not all(w["frames"] == 220 and w["uncapped"] for w in wall)
                or not all(g["frames"] == 180 and not g["droppedZones"] and not g["droppedFrames"] for g in gpu)):
            raise ValueError(f"{folder}/{name}: incomplete frame samples")

        # With draw off the renderer never updates its last geometry counters.
        no_site = layers and name.endswith("-no-site")
        if layers and ((drawing["frames"] == 0) != no_site
                       or drawing["shadows"]["rayCulling"] != (not name.endswith("-no-ray"))
                       or (name.endswith("-no-lights") and diag["siteLights"] != 0)
                       or (name.endswith("-no-shadows") and scene["Shadows"]["Triangles"] != 0)):
            raise ValueError(f"{folder}/{name}: layer controls did not take effect")
        camera = 0 if no_site else scene["Opaque"]["Triangles"] + scene["Blended"]["Triangles"]
        shadow = 0 if no_site else scene["Shadows"]["Triangles"]
        if not no_site and (not camera or not all(g["staticOpaque"] for g in gpu)):
            raise ValueError(f"{folder}/{name}: missing static site draws or timings")
        for (group, load), counts in totals.items():
            rows = diag["details"][group]
            expected = camera if load == "Camera" else shadow
            if sum(row[load]["Triangles"] for row in rows) != expected:
                raise ValueError(f"{folder}/{name}: {group} do not sum to {load} total")
            for row in rows:
                counts[row["Name"].removeprefix("PreGameComplex_")] += row[load]["Triangles"]

        # Average each view's two window medians. Blended is the HUD's shorter sample.
        views[name] = dict(camera=camera, shadow=shadow, offscreen=0 if no_site else scene["Offscreen"]["Triangles"],
                           batches=0 if no_site else scene["Batches"], textureMiB=0 if no_site else scene["TextureBytes"] / 2**20,
                           wall=mean(w["ms"]["median"] for w in wall),
                           wallP95=mean(w["ms"]["p95"] for w in wall),
                           gpu=mean(g["frame"]["medianMs"] for g in gpu),
                           gpuP95=mean(g["frame"]["p95Ms"] for g in gpu),
                           opaque=mean(g["staticOpaque"]["medianMs"] if g["staticOpaque"] else 0 for g in gpu),
                           blended=diag["times"][4]["Median"],
                           cascades=mean(g["cascadedShadows"]["medianMs"] for g in gpu))
        if layers:  # Each layer starts its own CPU counter window.
            views[name]["siteCPU"] = drawing["cpuMsPerFrame"] or 0
    if len(views) != manifest["pictures"]:
        raise ValueError(f"{folder}: missing or duplicate views")
    if layers:
        return views, True
    print(f"\n{folder} ({len(views)} views, mean triangles per view)")
    for (group, load), counts in totals.items():
        print(load, group, " | ".join(f"{item} {n / len(views):,.0f}" for item, n in counts.most_common(8)))
    return views, False


def ssim(before, after):
    files = ["-i", str(before), "-i", str(after)]
    result = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", *files, "-filter_complex", "ssim", "-f", "null", "-"],
                            capture_output=True, text=True, check=True)
    return re.search(r"All:(\S+)", result.stderr).group(1)


def report_layers(views, folder, images):
    modes = ("reference", "no-ray", "restored", "no-shadows", "no-lights", "no-site", "full")
    names = [key.removesuffix("-reference") for key in views if key.endswith("-reference")]
    for name in names:
        samples = [views[f"{name}-{mode}"] for mode in modes]
        if len({v["camera"] for v in samples if v["camera"]}) != 1:
            raise ValueError(f"{name}: camera geometry changed")
        print(name, "GPU ms", *(f"{mode} {v['gpu']:.3f}" for mode, v in zip(modes, samples)))
        if images:
            for mode in ("no-ray", "restored"):
                print(f"  SSIM vs {mode}", ssim(folder / f"{name}-reference.png", folder / f"{name}-{mode}.png"))
    print("\nMeans across views")
    for mode in modes:
        rows = [views[f"{name}-{mode}"] for name in names]
        print(f"{mode:12}", *(f"{key} {mean(r[key] for r in rows):.4f}"
                              for key in ("offscreen", "shadow", "batches", "siteCPU", "wall", "gpu", "opaque", "cascades")))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path, nargs="?")
    parser.add_argument("--images", action="store_true", help="compare matching PNGs with FFmpeg SSIM")
    args = parser.parse_args()
    old, layers = read(args.baseline)
    if layers:
        if args.candidate:
            parser.error("layer tests compare views within a single capture")
        return report_layers(old, args.baseline, args.images)
    if args.images and not args.candidate:
        parser.error("--images requires a candidate capture")
    new = read(args.candidate)[0] if args.candidate else old
    if old.keys() != new.keys():
        parser.error("camera names do not match")
    print("\nViews by baseline GPU time (ms)")
    print("view                        camera  shadows    wall     GPU   opaque   blend cascades")
    for name in sorted(old, key=lambda k: -old[k]["gpu"]):
        for label, row in [(name, old[name])] + ([("  candidate", new[name])] if args.candidate else []):
            print(f"{label:26} {row['camera']:7} {row['shadow']:8} {row['wall']:7.3f} {row['gpu']:7.3f}"
                  f" {row['opaque']:8.3f} {row['blended']:7.3f} {row['cascades']:8.3f}")
        if args.images:
            print("  SSIM", ssim(args.baseline / f"{name}.png", args.candidate / f"{name}.png"))
    print("\nMeans across views")
    for metric in next(iter(old.values())):
        a, b = (mean(row[metric] for row in sweep.values()) for sweep in (old, new))
        print(f"{metric:12} {a:12,.4f}", end="")
        if args.candidate:
            print(f" -> {b:12,.4f}", f"{b / a - 1:+.2%}" if a else "", end="")
        print()


if __name__ == "__main__":
    main()
