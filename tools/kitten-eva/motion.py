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
            # Keep elbows outside the suit. Protract and lower the shoulder
            # under the helmet rim so the glove can sweep in front of the pack.
            scapula = "Scapula" + side
            phase = 8 * pi * t * sign
            s, c = sin(phase), cos(phase)
            across = (1 - sign * swing) * .5
            lead = .5 + .5 * sign * sin(.5 * beat)
            extension = .5 + .4 * s
            extension += (across * (.68 + .32 * lead) - extension) * mix
            roll = Quaternion(Z, -sign * (.38 + .25 * extension))
            rotate(scapula, roll)
            slide = Vector((sign * (3.2 - .15*extension), -5.7 - 2.2*extension, -2.3)) * unit
            blade = rig.pose.bones[scapula]
            blade.location = (rig.matrix_world @ blade.bone.matrix_local).inverted().to_3x3() @ slide
            blade.keyframe_insert('location', frame=frame, group=scapula)

            # Directions in the chest frame, expressed as out, forward, down.
            def move(circle, floss):
                v = Vector(circle).lerp(Vector(floss), mix)
                return upper @ Vector((sign * v.x, -v.y, -v.z))

            # Dip between sweeps, then let the forearms lift on the accents.
            dip = 1 - swing * swing
            arm_dir = move((.82, .9 + .16*s, 1.46 + .17*c),
                           (.8 - .62*extension, .48 + .85*extension, 1.32 - .18*across + .23*dip))
            fore_dir = move((.8 - .8*s, .68 + .64*s, .82 + .73*c),
                            (1 - 2.15*extension, .39 + 1.13*extension, .58 + .14*across + .38*dip))
            arm = aim(shoulder, elbow, arm_dir, upper @ roll)
            fore = aim(elbow, wrist, fore_dir, arm)
            curl = Quaternion(Z, -sign * (.09 + .12 * extension))
            rotate(wrist, fore.inverted() @ upper @ curl @ upper.inverted() @ fore)
    action = rig.animation_data.action
    action.name = 'Windmill Floss'
    action.use_fake_user = True
    scene.frame_set(1)
    return action
