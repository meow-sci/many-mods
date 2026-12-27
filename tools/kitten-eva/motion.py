"""Windmill Floss. All choreography is keyed on pose bones in Blender."""
from math import sin, cos, pi, sqrt
import bpy
from mathutils import Vector, Quaternion

X, Y, Z = (Vector(v) for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)))


def dance(rig):
    scene = bpy.context.scene
    scene.render.fps, scene.render.fps_base = 30, 1
    scene.frame_start, scene.frame_end = 1, 150  # frame 151 is the loop endpoint
    rig.animation_data_create()
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    scene.frame_set(1)
    rest = {b.name: (rig.matrix_world @ b.matrix_local).to_quaternion() for b in rig.data.bones}
    pos = {b.name: (rig.matrix_world @ b.matrix_local).translation for b in rig.data.bones}
    unit = (pos["Chest_M"] - pos["Root_M"]).length / 19.32
    last = {}

    def key(name, q):
        b = rig.pose.bones[name]
        b.rotation_mode = 'QUATERNION'
        if name in last and q.dot(last[name]) < 0:
            q.negate()
        last[name] = q.copy()
        b.rotation_quaternion = q
        b.keyframe_insert('rotation_quaternion', frame=frame, group=name)

    def rotate(name, delta):
        key(name, rest[name].inverted() @ delta @ rest[name])

    def aim(name, end, direction, parent):
        v = parent @ (pos[end] - pos[name])
        turn = v.rotation_difference(direction)
        rotate(name, parent.inverted() @ turn @ parent)
        return turn @ parent

    for frame in range(1, 152, 2):
        t = (frame - 1) / 150
        beat = 12 * pi * t
        # Two outside circles bookend three double-time floss sweeps.
        mix = min(1, max(0, (min(t, 1-t) - .205) / .065))
        mix = mix * mix * (3 - 2 * mix)
        swing = sin(beat)
        shift = unit * Vector((-2.55 * swing, 0, -2.05 - .48 * cos(2 * beat)))
        hips = Quaternion(Z, -.13 * swing)
        rotate("Root_M", hips)
        root = rig.pose.bones["Root_M"]
        root.location = (rig.matrix_world @ root.bone.matrix_local).inverted().to_3x3() @ shift
        root.keyframe_insert('location', frame=frame, group=root.name)
        upper = Quaternion(Y, .13 * swing) @ Quaternion(Z, .18 * sin(beat - .5))
        rotate("Spine1_M", hips.inverted() @ upper)
        rotate("Neck_M", upper.inverted() @ Quaternion(X, .075 * cos(beat * 2)))

        for sign, side in [(1, "_L"), (-1, "_R")]:
            # Analytic knee bend. Keep ankle targets planted as the pelvis bounces.
            hip, knee, ankle = (n + side for n in ("Hip", "Knee", "Ankle"))
            origin = pos["Root_M"] + shift + hips @ (pos[hip] - pos["Root_M"])
            reach = pos[ankle] - origin
            a, b = (pos[hip] - pos[knee]).length, (pos[knee] - pos[ankle]).length
            d = reach.length
            if not abs(a-b) < d < a+b:
                raise ValueError(f"Unreachable foot at {frame}: {side}")
            axis = reach.normalized()
            pole = Vector((sign * (.38 + .32 * cos(beat)), -1, 0))
            pole = (pole - axis * pole.dot(axis)).normalized()
            along = (a*a - b*b + d*d) / (2*d)
            thigh = axis * along + pole * sqrt(max(0, a*a - along*along))
            leg = aim(hip, knee, thigh, hips)
            shin = aim(knee, ankle, reach - thigh, leg)
            rotate(ankle, shin.inverted())

            shoulder, elbow, wrist = (n + side for n in ("Shoulder", "Elbow", "Wrist"))
            # Windmills tilt outwards to clear the head. In the floss, alternate
            # which hand passes behind the waist on successive beats.
            phase = 8 * pi * t * sign
            circle = Vector((sign * (.86 - .61 * cos(phase)), -1.18 * sin(phase), -.8 - .71 * cos(phase)))
            depth = -sign * max(-1, min(1, 2 * cos(beat * .5 + pi/4)))
            sweep = Vector((1.1 * swing + sign * .19, depth * (.68 - .24 * sign * swing), -.9))
            # Travel round the outside of the hip when switching depth.
            if abs(depth) < 1:
                sweep.x += sign * (1 - abs(depth)) * .55
            arm = aim(shoulder, elbow, circle.lerp(sweep, mix), upper)
            fore = circle.lerp(sweep + Vector((.48*swing, depth*.35, .06)), mix)
            fore.y -= .23 * cos(phase) * (1-mix)
            fore.z += .46 * (1-mix)
            aim(elbow, wrist, fore, arm)
            rotate(wrist, Quaternion(X, .13 * sin(beat - .6)))
    action = rig.animation_data.action
    action.name = 'Windmill Floss'
    action.use_fake_user = True
    scene.frame_set(1)
    return action
