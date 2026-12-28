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
        # The windmill and floss pass through neutral together at 1/4 and 3/4.
        mix = min(1, max(0, (min(t, 1-t) - .205) / .065))
        mix = mix * mix * (3 - 2 * mix)
        swing = sin(beat)
        shift = unit * Vector((-2.55 * swing, 0, -2.05 - .48 * cos(2 * beat)))
        hips = Quaternion(Z, -.13 * swing)
        rotate("Root_M", hips)
        root = rig.pose.bones["Root_M"]
        root.location = (rig.matrix_world @ root.bone.matrix_local).inverted().to_3x3() @ shift
        root.keyframe_insert('location', frame=frame, group=root.name)
        # Turn the rear shoulder away as the opposite glove crosses the belly.
        phase = 8 * pi * t
        windmill = -sin(phase) * (1 - mix)
        circle = cos(phase) * (1 - mix)
        floss = swing * mix
        upper = Quaternion(Y, .13 * swing) @ Quaternion(Z, .44 * windmill + .56 * floss)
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
            # Mirror the two arms in the chest frame. On each hip accent one
            # reaches across the front as the other circles behind the hip.
            scapula = "Scapula" + side
            depth = sign * (windmill + floss)
            front = max(0, -depth)
            back = max(0, depth)
            lateral = 1 - depth * depth
            roll = Quaternion(Z, -sign * (.41 + .22 * front - .36 * back))
            rotate(scapula, roll)
            # Widen the arc on the way past the folded MMU handles.
            slide = Vector((sign * (6 - 2.95*front + 3.8*back + 2.1*back*lateral),
                            -6.7 - 1.1*front + 3.3*back + 3*front*lateral, -2.5)) * unit
            blade = rig.pose.bones[scapula]
            blade.location = (rig.matrix_world @ blade.bone.matrix_local).inverted().to_3x3() @ slide
            blade.keyframe_insert('location', frame=frame, group=scapula)

            def move(out, forward, down):
                return upper @ Vector((sign * out, -forward, -down))

            arm_dir = move(1 - .83*front - .4*front*lateral, .46 + .87*front - .63*back,
                           1.02 + .12*front - .12*back + .14*circle)
            fore_dir = move(1 - 2.15*front - .18*back,
                            .32 + 1.13*front - 2.32*back,
                            .64 + .24*lateral + .62*circle)
            arm = aim(shoulder, elbow, arm_dir, upper @ roll)
            fore = aim(elbow, wrist, fore_dir, arm)
            curl = Quaternion(Z, -sign * (.1 + .1*front + .03*back))
            rotate(wrist, fore.inverted() @ upper @ curl @ upper.inverted() @ fore)
    action = rig.animation_data.action
    action.name = 'Windmill Floss'
    action.use_fake_user = True
    scene.frame_set(1)
    return action
