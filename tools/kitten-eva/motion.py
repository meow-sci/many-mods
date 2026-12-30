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
FRONT = (3, 8.7, 2.7, .62,  .08, 1.4, 1,  0, 1.3, 1, .08)


def smooth(t):
    return .5 - .5 * cos(pi * min(1, max(0, t)))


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

    def aim(name, end, direction, parent, twist_angle=0):
        v = parent @ (pos[end] - pos[name])
        turn = v.rotation_difference(direction)
        if twist_angle:
            turn = Quaternion(direction, twist_angle) @ turn
        rotate(name, parent.inverted() @ turn @ parent)
        return turn @ parent

    for frame in range(1, 152):
        # Two mirrored pairs per five seconds. Start at the low point and
        # complete a full front circle before the separate out/pull/return.
        tick = (frame - 1 + 3.5) % 75
        direction = 1 if tick < 37.5 else -1
        t = tick % 37.5
        orbit = smooth(min(t, 24 - t) / 3.5)
        angle = 2*pi * (t - 3.5) / 17
        across = -direction * sin(angle)
        lift = orbit * (.5 - .5*cos(angle))
        pull = 1 - cos(pi * (t - 24) / 13.5)**4 if t > 24 else 0
        side_sign = direction if t < 12 else -direction
        sway = side_sign * (1 - 2*pull) * (1 - orbit) + across * orbit
        twist = side_sign * (.64 + .02*pull) * (1 - orbit) + .67*across*orbit
        shift = unit * Vector((-5.1*sway, 0, -3.6 + .75*sway*sway + .65*lift))
        hips = Quaternion(Z, -.11 * sway)
        rotate("Root_M", hips)
        root = rig.pose.bones["Root_M"]
        root.location = (rig.matrix_world @ root.bone.matrix_local).inverted().to_3x3() @ shift
        root.keyframe_insert('location', frame=frame, group=root.name)
        upper = Quaternion(Y, .235*sway) @ Quaternion(X, -.14*lift) @ Quaternion(Z, twist)
        rotate("Spine1_M", hips.inverted() @ upper)
        head = Quaternion(Z, twist * .2) @ Quaternion(Y, .16*sway) @ Quaternion(X, -.598*lift)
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
            else:
                pose = blend(CROSS, PULL, pull)
                pose = blend(pose, LOW, 2.25 * pull * (1 - pull))
            pose = blend(pose, FRONT, orbit)
            x, y, z, roll, ax, ay, az, fx, fy, fz, curl = pose
            scapula = "Scapula" + side
            blade = rig.pose.bones[scapula]
            slide = Vector((sign*x, -y, -z)) * unit
            blade.location = (rig.matrix_world @ blade.bone.matrix_local).inverted().to_3x3() @ slide
            blade.keyframe_insert('location', frame=frame, group=scapula)
            turn = Quaternion(Z, -sign * roll)
            rotate(scapula, turn)
            # Trace a circle in front of the suit by rotating the upper arm
            # and forearm together. Bend the elbow to bring the glove up
            # under the visor while the kitten tips its head back.
            ax += (1.6 if sign * across > 0 else .04) * sign * across * orbit
            fx += (sign * 1.34 * across - .26) * orbit
            az += (.34 - 1.41 * lift - .55 * across**2) * orbit
            fz += (.55 - 3.05 * lift - .44 * across**2) * orbit
            arm = aim("Shoulder" + side, "Elbow" + side, upper @ Vector((sign*ax, -ay, -az)), upper @ turn)
            # Turn the forearm inward on the low sweep so the inside of
            # the sleeve rolls away from the seam at the shoulder.
            fore = aim("Elbow" + side, "Wrist" + side, upper @ Vector((sign*fx, -fy, -fz)),
                       arm, sign * .80 * orbit * (1 - lift))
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
    for half in range(4):
        start = 1 + 37.5 * half
        side = "R" if half % 2 == 0 else "L"
        for offset, name in ((0, "Low"), (4.25, "Rise"), (8.5, "Crest"), (12.75, "Fall"),
                             (17, "Low again"), (20.5, "Out"), (27.25, "Thread"), (34, "Return")):
            action.pose_markers.new(f"{name} {side}").frame = round(start + offset)
    scene.frame_set(1)
    return action
