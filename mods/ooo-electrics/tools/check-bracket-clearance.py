"""Verify the reusable lamp hardware and continuous rotation clearance in Blender.

From the mod directory:
    blender -b --python-exit-code 1 --python tools/check-bracket-clearance.py
Pass -- --art <directory> to check an alternate set of Blender sources.
"""

import argparse
import math
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree


ART = Path(__file__).resolve().parents[1] / "art"
PARTS = {"LightPod": 1, "LightTwin": 2, "LightFloodS": 4, "LightFlood": 6, "LightBar8": 8}
PITCH = .125
SIDES = {"Left": -1, "Right": 1}
EPSILON = 1e-6  # metres


def check(condition, message):
    if not condition:
        raise ValueError(message)


def matrix_close(a, b):
    return all(abs(x-y) < EPSILON for row_a, row_b in zip(a, b) for x, y in zip(row_a, row_b))


def geometry(instance, graph):
    """Read the evaluated render geometry at its assembly placement."""
    collection = instance.instance_collection
    check(collection.instance_offset.length < EPSILON, f"{collection.name}: expected zero instance offset")
    source = collection.objects[collection.name]
    evaluated = source.evaluated_get(graph)
    transform = instance.matrix_world @ evaluated.matrix_world
    mesh = evaluated.to_mesh()
    try:
        mesh.calc_loop_triangles()
        return ([transform @ vertex.co for vertex in mesh.vertices],
                [triangle.vertices[:] for triangle in mesh.loop_triangles])
    finally:
        evaluated.to_mesh_clear()


def hardware(instances, name, art):
    """Both stationary placements must link the same canonical hardware prototype."""
    model = "Light" + name
    template = "RoverLights_" + name
    expected = {name + side for side in SIDES}
    matching = [instance for instance in instances
                if instance.instance_collection.name == model or instance.get("ksa_template") == template]
    check({instance.get("ksa_key") for instance in matching} == expected and len(matching) == 2,
          f"Expected two {name} placements")
    placements = {instance["ksa_key"].removeprefix(name): instance for instance in matching}
    for instance in placements.values():
        collection = instance.instance_collection
        check(instance.parent is None and instance.animation_data is None and not instance.constraints and
              instance.get("ksa_template") == template and
              collection.name == model and collection.library is not None and
              Path(bpy.path.abspath(collection.library.filepath)).resolve() == art / "Library.blend",
              f"{instance.name}: expected stationary {model} linked from Library.blend")
    left, right = placements["Left"], placements["Right"]
    check(left.instance_collection == right.instance_collection, f"{name} placements do not share a prototype")
    position = right.matrix_world.translation
    check(position.x > 0 and abs(position.y) < EPSILON and abs(position.z) < EPSILON and
          matrix_close(right.matrix_world.to_3x3(), Matrix.Identity(3)),
          f"{name}: right placement must be unscaled, on the positive X axis")
    opposite = Matrix.Rotation(math.pi, 4, "Z") @ right.matrix_world
    check(matrix_close(left.matrix_world, opposite), f"{name} placements must be symmetrical")
    return placements


def swept_clearance(vertices, center, brackets, label):
    """Prove the full sweep clears the mount and stationary brackets.

    Rotation about Blender X keeps every vertex's lateral coordinate constant.
    Each head triangle stays above the lowest point of the cylinder swept by
    its vertices. Every bracket triangle must either stay outside that lateral
    interval or lie below the cylinder. This covers the continuous sweep.
    """
    low_x = min(vertex.x for vertex in vertices)
    high_x = max(vertex.x for vertex in vertices)
    radius = max(math.hypot(vertex.y - center.y, vertex.z - center.z) for vertex in vertices)
    floor = center.z - radius
    check(floor > EPSILON, f"{label}: moving head intersects the mounting plane")
    clearance = floor
    for bracket_vertices, faces in brackets.values():
        for face in faces:
            points = [bracket_vertices[index] for index in face]
            if max(point.x for point in points) + EPSILON < low_x:
                continue
            if min(point.x for point in points) - EPSILON > high_x:
                continue
            clearance = min(clearance, floor - max(point.z for point in points))
    check(clearance > EPSILON, f"{label}: moving head enters the bracket/foot sweep")
    return clearance


def pin_engagement(bracket, pin, head, center, direction, label):
    """Check the actual surfaces along the stationary hinge axis."""
    outward = Vector((direction, 0, 0))
    bracket_tree = BVHTree.FromPolygons(*bracket, all_triangles=True)
    pin_tree = BVHTree.FromPolygons(*pin, all_triangles=True)
    head_tree = BVHTree.FromPolygons(*head, all_triangles=True)

    # Start rays beyond each hardware envelope, using the same axis for both.
    extent = max(abs(vertex.x-center.x) for vertices, _ in (bracket, pin, head) for vertex in vertices)
    inside, outside = center - outward * (extent + .001), center + outward * (extent + .001)
    housing_hit, *_ = head_tree.ray_cast(outside, -outward)
    ear_inner, *_ = bracket_tree.ray_cast(inside, outward)
    ear_outer, *_ = bracket_tree.ray_cast(outside, -outward)
    pin_inner, *_ = pin_tree.ray_cast(inside, outward)
    pin_outer, *_ = pin_tree.ray_cast(outside, -outward)
    check(all(hit is not None for hit in (housing_hit, ear_inner, ear_outer, pin_inner, pin_outer)),
          f"{label}: expected housing, ear and pin along the hinge axis")
    check((ear_inner-housing_hit).dot(outward) > EPSILON, f"{label}: ear touches the housing")
    check((housing_hit-pin_inner).dot(outward) > EPSILON and
          (pin_outer-ear_outer).dot(outward) > EPSILON,
          f"{label}: pin must pass through the bracket and enter the housing")
    # The 15 mm shaft must end inside the 21.6 mm collar. A protruding
    # shaft is wider than the hex head across flats and breaks its silhouette.
    shaft = []
    collar = []
    for vertex in pin[0]:
        radial_distance = math.hypot(vertex.y - center.y, vertex.z - center.z)
        (shaft if radial_distance < .009 else collar).append(vertex.dot(outward))
    check(shaft and collar and max(shaft) + EPSILON < max(collar),
          f"{label}: shaft end must be recessed behind the collar face")


def check_part(art, part, count):
    bpy.ops.wm.open_mainfile(filepath=str(art / f"{part}.blend"))
    scene = bpy.context.scene
    scene.frame_set(0)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    hinge = scene.objects["Hinge"]
    center = hinge.matrix_world.translation
    check(hinge.parent is None and matrix_close(hinge.matrix_world.to_3x3(), Matrix.Identity(3)),
          f"{part}: hinge must be neutral at frame 0")
    check((center - Vector((0, 0, .072))).length < EPSILON, f"{part}: 72 mm hinge")
    instances = [obj for obj in scene.objects if obj.instance_type == "COLLECTION"]
    brackets = hardware(instances, "Bracket", art)
    pins = hardware(instances, "Pivot", art)
    for side in SIDES:
        check(matrix_close(brackets[side].matrix_world, pins[side].matrix_world),
              f"{part} {side}: pin and bracket placements differ")
    bracket_meshes = {side: geometry(instance, graph) for side, instance in brackets.items()}
    pin_meshes = {side: geometry(instance, graph) for side, instance in pins.items()}
    for side, (vertices, _) in bracket_meshes.items():
        floor = min(vertex.z for vertex in vertices)
        check(abs(floor) < EPSILON, f"{part} {side}: foot must sit on the mounting plane")

    moving = {obj["ksa_key"]: obj for obj in instances if obj.parent == hinge}
    expected = {}
    for i in range(count):
        suffix = "" if count == 1 else f"{i+1:02}"
        x = (i-(count-1)/2)*PITCH
        expected["Head"+suffix] = ("LightPod_Head", x)
        expected["Cooler"+suffix] = ("LightPod_Cooler", x)
        if i < count-1:
            expected["Spacer"+suffix] = ("LightBar_Spacer", x+PITCH/2)
        expected[f"Plate{i+1:02}"] = ("LightOopsPlacard", None)
        for j in range(1, 5):
            expected[f"BoltHead{i+1:02}Plate{j:02}"] = ("LightBolt", None)
    check(moving.keys() == expected.keys(), f"{part}: every head, cooler, spacer and placard must move with the hinge")
    for key, instance in moving.items():
        model, x = expected[key]
        collection = instance.instance_collection
        check(collection.name == model and collection.library is not None and
              Path(bpy.path.abspath(collection.library.filepath)).resolve() == art / "Library.blend",
              f"{part} {key}: canonical linked geometry")
        if x is not None:
            check(matrix_close(instance.matrix_world.to_3x3(), Matrix.Identity(3)) and
                  (instance.matrix_world.translation - (center + Vector((x, 0, 0)))).length < EPSILON,
                  f"{part} {key}: expected placement on 125 mm pitch")
    bolts = {obj["ksa_key"]: obj for obj in instances if obj.get("ksa_key", "").startswith("Bolt")}
    stationary_bolts = {key: obj for key, obj in bolts.items() if obj.parent is None}
    check(stationary_bolts.keys() == {f"BoltPivot{side}" for side in SIDES} |
          {f"BoltFoot{side}{i:02}" for side in SIDES for i in (1, 2)}, f"{part}: stationary hex-head bolts")
    for key, obj in bolts.items():
        collection = obj.instance_collection
        check(collection.name == "LightBolt" and collection.library is not None and
              Path(bpy.path.abspath(collection.library.filepath)).resolve() == art / "Library.blend",
              f"{part} {key}: canonical linked hex-head bolt")
    # Foot bolts are stationary obstacles. Pivot bolts lie outside the hinge
    # bearing and share the pin's intentional engagement with the housing.
    obstacles = {**bracket_meshes, **{key: geometry(obj, graph) for key, obj in stationary_bolts.items()
                                    if "Foot" in key}}
    # Evaluate every visible moving mesh, including bent and truncated fin geometry.
    meshes = {key: geometry(instance, graph) for key, instance in moving.items()}
    clearance = min(swept_clearance(vertices, center, obstacles, f"{part} {name}")
                    for name, (vertices, _) in meshes.items())
    stationary_meshes = [geometry(obj, graph) for obj in stationary_bolts.values()]
    bounds = [vertex.x for vertices, _ in (*meshes.values(), *bracket_meshes.values(), *pin_meshes.values(), *stationary_meshes)
              for vertex in vertices]
    check(abs(min(bounds) + count*PITCH/2) < EPSILON and abs(max(bounds)-count*PITCH/2) < EPSILON,
          f"{part}: incorrect overall assembly width")
    for side, direction in SIDES.items():
        suffix = "" if count == 1 else "01" if direction < 0 else f"{count:02}"
        head = meshes["Head" + suffix]
        pin_engagement(bracket_meshes[side], pin_meshes[side], head, center, direction, f"{part} {side}")
    print(f"{part}: 360-degree sweep clear, at least {clearance * 1000:.2f} mm above feet/mount")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--art", type=Path, default=ART)
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    for part, count in PARTS.items():
        check_part(args.art.resolve(), part, count)


if __name__ == "__main__":
    main()
