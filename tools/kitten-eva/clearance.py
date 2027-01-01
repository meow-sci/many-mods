"""Check the active EVA Action against the posed suit and attached equipment."""
from collections import defaultdict
from math import ceil, floor

import bpy
from mathutils.bvhtree import BVHTree
import numpy as np


def region(body, vertex):
    strongest = max(vertex.groups, key=lambda g: g.weight)
    name = body.vertex_groups[strongest.group].name
    if name.startswith("Shoulder"):
        return "upper arm"
    if name.startswith("Elbow"):
        return "forearm"
    if name.startswith(("Wrist", "Cup")) or "Finger" in name:
        return "glove"
    if name.startswith("Scapula"):
        return "socket"
    return "suit"


def body_regions(body):
    labels = [region(body, v) for v in body.data.vertices]
    groups = defaultdict(list)
    for triangle in body.data.loop_triangles:
        indices = tuple(triangle.vertices)
        # Majority vote, using the first vertex to break three-way ties.
        a, b, c = (labels[i] for i in indices)
        groups[b if b == c else a].append(indices)
    return dict(groups)


def positions(obj, graph):
    posed = obj.evaluated_get(graph)
    vertices = posed.data.vertices
    xyz = np.empty(len(vertices) * 3, dtype=np.float32)
    vertices.foreach_get("co", xyz)
    world = np.array(posed.matrix_world)
    return (xyz.reshape((-1, 3)) @ world[:3, :3].T + world[:3, 3]).tolist()


def check():
    scene = bpy.context.scene
    objects = bpy.data.objects
    action = objects["EVA"].animation_data.action
    body = objects["model:KittyBody"]
    groups = body_regions(body)
    equipment = ["KittyHelmet_Combined", "KittyHelmet_Glass"]
    # Match the embedded dance. For custom clips include the pack, even if
    # the author left its collection unchecked when switching Actions.
    pack = bpy.context.view_layer.layer_collection.children.get("MMU geometry")
    if pack and action.name not in {"Windmill Floss", "You can't C me", "Dab", "Griddy", "Neat", "Running Man", "Roger Rabbit"}:
        pack.exclude = False
    if not pack or not pack.exclude:
        equipment.extend(("KSA_MMU", "KSA_MMU_arm", "KSA_MMU_handles"))
    meshes = {name: [tuple(t.vertices) for t in objects[name].data.loop_triangles]
              for name in equipment}
    hits = defaultdict(list)
    start, end = action.frame_range
    steps = ceil(end - start) * 2
    for i in range(steps + 1):
        frame = start + (end - start) * i / steps
        scene.frame_set(floor(frame), subframe=frame % 1)
        graph = bpy.context.evaluated_depsgraph_get()
        points = positions(body, graph)
        trees = {name: BVHTree.FromPolygons(points, faces, all_triangles=True)
                 for name, faces in groups.items()}
        for name, faces in meshes.items():
            trees[name] = BVHTree.FromPolygons(positions(objects[name], graph), faces,
                                              all_triangles=True)
        for limb in ("glove", "forearm", "upper arm"):
            for obstacle in ("suit", "socket", *equipment):
                # The upper sleeve joins the shoulder here. Shared seam vertices
                # elsewhere on this continuous skin also count as contact by design.
                if limb == "upper arm" and obstacle == "socket":
                    continue
                pairs = trees[limb].overlap(trees[obstacle])
                if obstacle in groups:
                    pairs = [(a, b) for a, b in pairs
                             if set(groups[limb][a]).isdisjoint(groups[obstacle][b])]
                if pairs:
                    hits[limb, obstacle].append(frame)
    for (limb, obstacle), frames in hits.items():
        print(f"{limb} vs {obstacle}: {len(frames)} samples, first frame {frames[0]:g}")
    if hits:
        raise ValueError(f"Arm intersections in {action.name}")
    print(f"{action.name}: {steps + 1} poses clear of suit and {', '.join(equipment)}")


if __name__ == "__main__":
    check()
