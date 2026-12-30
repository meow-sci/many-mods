"""Bake the evaluated Blender Action to a named, parent-local KSA clip."""
import argparse
import math
from pathlib import Path
import struct
import sys

import bpy


def export(rig, path):
    scene = bpy.context.scene
    ad = rig.animation_data
    action = ad.action
    if not action:
        raise ValueError("Select an Action on the EVA armature")
    # The game applies helmet masking after the clip is sampled.
    for bone in rig.pose.bones:
        mask = bone.constraints.get('EVA helmet preview')
        if mask:
            mask.mute = True
    start, end = action.frame_range
    fps = scene.render.fps / scene.render.fps_base
    steps = math.ceil(end - start)
    if not 1 <= steps <= 18000 or not 0 < fps <= 240 or (end-start)/fps > 3600:
        raise ValueError("Expected 1..18000 frame intervals and at most 240 fps")
    bones = rig.data.bones
    names = [n for n in rig['eva_joints'] if n != 'root']
    rest = {n: bones[n].parent.matrix_local.inverted() @ bones[n].matrix_local for n in names}
    tracks = {n: [] for n in names}
    active = set()
    previous = {}
    for i in range(steps + 1):
        f = start + (end - start) * i / steps
        scene.frame_set(math.floor(f), subframe=f % 1)
        pose = rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
        if any(abs(x-y) > 5e-5 for row, base in zip(pose["root"].matrix, bones["root"].matrix_local)
               for x, y in zip(row, base)):
            raise ValueError("KSA ignores root motion. Key Root_M instead.")
        for n in names:
            b = pose[n]
            local = b.parent.matrix.inverted() @ b.matrix
            if any(abs(x-y) > 5e-5 for r,s in zip(local, rest[n]) for x,y in zip(r,s)):
                active.add(n)
            p, q, scale = local.decompose()
            if n in previous and q.dot(previous[n]) < 0:
                q.negate()
            previous[n] = q
            sample = (*p, q.x, q.y, q.z, q.w, *scale)
            if not all(map(math.isfinite, sample)) or min(scale) <= 0:
                raise ValueError(f"Invalid transform on {n} at frame {f}")
            tracks[n].append(struct.pack('<10f', *sample))
    if not active:
        raise ValueError("No keyed motion on this rig")
    with path.open('wb') as out:
        out.write(struct.pack('<4sIIf', b'EVA1', len(active), steps + 1, (end-start)/fps))
        for n in sorted(active):
            for name in (n, bones[n].parent.name):
                data = name.encode()
                out.write(struct.pack('B', len(data)) + data)
            out.writelines(tracks[n])
    print(f"{action.name}: {len(active)} tracks, {steps+1} samples, {(end-start)/fps:g}s -> {path}")


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('output', type=Path)
    parser.add_argument('--action')
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    rig = bpy.data.objects['EVA']
    if args.action:
        action = bpy.data.actions[args.action]
        rig.animation_data.action = None
        for bone in rig.pose.bones:
            bone.matrix_basis.identity()
        rig.animation_data.action = action
    export(rig, args.output)
