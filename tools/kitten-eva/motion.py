"""Windmill Floss. All choreography is keyed on pose bones in Blender."""
from math import sin, cos, pi, sqrt
import bpy
from mathutils import Vector, Quaternion

X, Y, Z = (Vector(v) for v in ((1, 0, 0), (0, 1, 0), (0, 0, 1)))


# Each pose gives the scapula slide in cm, its roll, the upper and lower
# arm directions (out, forward, down) and the angle of the glove.
OUT = (5.6, 6.7, 2.6, .41,  1, .63, .87,   1, 1.3, .53, .17)
CROSS = (3, 6.9, 2.5, .63,  .04, 1.33, 1.04,  -1.15, 1.45, .64, .2)
REAR = (3.08, -8, 2.43, -.72,  -.36, -1.9, .99,  -1.53, -.93, 1.04, -.17)
FLANK = (7.55, -.75, 3.09, .14,  1.21, -.51, .94,  .05, -.98, 1.25, -.27)
PULL = (8, 5.7, 2.7, .22,  1, .1, .76,  1.36, -.41, .37, .08)
LOW = (5.45, 6, 2.6, .4,  .93, .74, 1.3,  .78, .68, 1.34, .09)
HIGH = (3, 8.7, 2.7, .62,  .13, 1.4, .75,  -.38, 1.3, -.52, .1)


def blend(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b, strict=True))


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

    for frame in range(1, 152):
        # Three six-count phrases. Each side gets out, thread, return, then
        # both gloves circle together to set up the mirrored half.
        tick = (frame - 1) % 50
        side_sign = 1 if tick < 25 else -1
        offset = tick % 25
        pull = .5 - .5 * cos(pi * offset / 8) if offset < 16 else 0
        # The last nine frames carry both arms up and over, under the visor.
        u = max(0, (offset - 16) / 9)
        transfer = .5 - .5 * cos(pi * u)
        lift = sin(pi * u) ** 2
        sway = side_sign * (1 - 2 * (pull + transfer))
        twist = side_sign * (.64 + .02*pull - 1.28*transfer)
        shift = unit * Vector((-5.1*sway, 0, -3.6 + .75*sway*sway + .65*lift))
        hips = Quaternion(Z, -.11 * sway)
        rotate("Root_M", hips)
        root = rig.pose.bones["Root_M"]
        root.location = (rig.matrix_world @ root.bone.matrix_local).inverted().to_3x3() @ shift
        root.keyframe_insert('location', frame=frame, group=root.name)
        upper = Quaternion(Y, .235*sway) @ Quaternion(X, -.17*lift) @ Quaternion(Z, twist)
        rotate("Spine1_M", hips.inverted() @ upper)
        head = Quaternion(Z, twist * .2) @ Quaternion(Y, .16*sway) @ Quaternion(X, -.25*lift)
        rotate("Neck_M", upper.inverted() @ head)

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
            pole = Vector((sign * (.47 - .32 * sign * sway), -1, 0))
            pole = (pole - axis * pole.dot(axis)).normalized()
            along = (a*a - b*b + d*d) / (2*d)
            thigh = axis * along + pole * sqrt(max(0, a*a - along*along))
            leg = aim(hip, knee, thigh, hips)
            shin = aim(knee, ankle, reach - thigh, leg)
            rotate(ankle, shin.inverted())

            if sign == side_sign:
                # Round the near hip before pulling the fist across the lower
                # back. Retrace the same arc before both arms lift together.
                pose = blend(OUT, REAR, pull)
                pose = blend(pose, FLANK, 3 * pull * (1 - pull))
                pose = blend(pose, CROSS, transfer)
            else:
                pose = blend(CROSS, PULL, pull)
                pose = blend(pose, OUT, transfer)
                pose = blend(pose, LOW, 2.25 * pull * (1 - pull))
            pose = blend(pose, HIGH, lift)
            x, y, z, roll, ax, ay, az, fx, fy, fz, curl = pose
            scapula = "Scapula" + side
            blade = rig.pose.bones[scapula]
            slide = Vector((sign*x, -y, -z)) * unit
            blade.location = (rig.matrix_world @ blade.bone.matrix_local).inverted().to_3x3() @ slide
            blade.keyframe_insert('location', frame=frame, group=scapula)
            turn = Quaternion(Z, -sign * roll)
            rotate(scapula, turn)
            arm = aim("Shoulder" + side, "Elbow" + side, upper @ Vector((sign*ax, -ay, -az)), upper @ turn)
            fore = aim("Elbow" + side, "Wrist" + side, upper @ Vector((sign*fx, -fy, -fz)), arm)
            bend = Quaternion(Z, -sign * curl)
            rotate("Wrist" + side, fore.inverted() @ upper @ bend @ upper.inverted() @ fore)

            # The loose fist tightens on the pull and relaxes through the arc.
            squeeze = .92 + .08 * pull - .12 * lift
            for digit in ("Index", "Middle", "Pinky"):
                for joint, angle in ((1, .84), (2, 1.08)):
                    rotate(f"{digit}Finger{joint}{side}", Quaternion(Y, sign * angle * squeeze))
            rotate("ThumbFinger2" + side, Quaternion(X, -.52 * squeeze))
    action = rig.animation_data.action
    action.name = 'Windmill Floss'
    action.use_fake_user = True
    for start in (1, 51, 101):
        for offset, name in ((0, "Out"), (8, "Thread"), (16, "Return"), (21, "Windmill")):
            for side, delay in (("L", 0), ("R", 25)):
                action.pose_markers.new(f"{name} {side}").frame = start + delay + offset
    scene.frame_set(1)
    return action
