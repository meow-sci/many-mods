"""Jazzy Proving Grounds. Two independently culled pieces, using only the existing Props and Signs atlases."""
import math

from kit import layout as lay
from proving_track import text


def remove_covered_letters(mesh):
    """Discard the original course map's lettering on the export copy, after the Proving islands have been packed."""
    import bake
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(mesh)
    surface = bm.faces.layers.int[bake.LAYER]
    white = bake.library.NAMES.index('PlasticWhite') + 1
    letters = {f for f in bm.faces if f[surface] == white}
    vertices = {v for f in letters for v in f.verts}
    assert vertices and all(f in letters for v in vertices for f in v.link_faces)
    bmesh.ops.delete(bm, geom=list(vertices), context='VERTS')
    bm.to_mesh(mesh)
    bm.free()


def nameplate(M, centre, face, width, height, back, front):
    """A backed enamel plate. Only the outward face carries the destination and its lit border."""
    right = (-face[1], face[0], 0)
    with M.piece('JazzyPlates', 'Signs', distance=200) as s:
        s.obox(lay.add(centre, lay.mul(face, (back + front) / 2)), lay.mul(face, (front - back) / 2),
               lay.mul(right, width / 2), (0, 0, height / 2))
        # obox closes the +X end last. Give the plate normal the X axis for the front cap.
        s.bm.faces.ensure_lookup_table()
        s.cell_faces([s.bm.faces[-1]], 'ProvingGrounds', axis=face)


# Sloping, cut vinyl profiles on deep metal channels. A narrow stencil bridge runs into the A's counter.
LETTER = {
    'J': [(0, 4.3), (2.6, 4.3), (2.6, 3), (3.2, 2.4), (5.7, 2.4), (6.3, 3), (6.3, 7.6),
          (2.2, 7.6), (2.2, 10), (9, 10), (9, 2), (7, 0), (2, 0), (0, 2)],
    'A': [(0, 0), (2.8, 10), (7.2, 10), (10, 0), (7.2, 0), (6.7, 1.9), (4.1, 1.9), (4.7, 4.1),
          (6.15, 4.1), (5.32, 7.3), (4.68, 7.3), (2.8, 0)],
    'Z': [(0, 0), (0, 2.2), (5.2, 7.6), (0, 7.6), (0, 10), (9, 10), (9, 7.8), (3.8, 2.4), (9, 2.4), (9, 0)],
    'Y': [(0, 10), (3.1, 10), (5, 6.1), (6.9, 10), (10, 10), (6.4, 3.65), (6.4, 0), (3.6, 0), (3.6, 3.65)],
}


def gateway(M):
    """Over the cart spur, before the last streetlamp and map. X across, Z up, depth toward the arriving driver."""
    from mcdeans_sign import inset
    gate = tuple(lay.L['proving']['gate'])
    path = next(pts for pts, closed in lay.paths() if not closed and pts[-1] == gate)
    face = lay.norm((*lay.sub(path[-7], gate), 0))
    right = (-face[1], face[0], 0)
    yaw = math.degrees(math.atan2(right[1], right[0]))
    frame = lay.Frame(lay.add(gate, lay.mul(face, 5.5)), yaw)

    def point(x, z, depth=0):
        return frame.site(x, -depth, z)

    def box(x, z, depth, width, height, thickness):
        s.obox(point(x, z, depth), lay.mul(right, width / 2), (0, 0, height / 2), lay.mul(face, thickness / 2))

    def solid(profile, back, front):
        s.rings([[point(x, z, depth) for x, z in profile] for depth in (back, front)])

    with M.piece('JazzyGate', 'Props', cell='PaintedBlueMetal', distance=500) as s:
        # Steel piers and knee braces, protected by a concrete shoe with a conspicuous two-colour collar.
        for side in (-1, 1):
            x = side * 5.3
            with s.cell('PropConcrete'):
                box(x, .15, 0, .96, 1, 1.10)
            with s.cell('BrushedSteel'):
                box(x, .69, 0, .84, .08, .94)
                for dx in (-.32, .32):
                    for d in (-.37, .37):
                        s.cyl_z(point(x + dx, 0, d)[:2], .054, .73, .81, 6)
                s.beam(point(x, 4.71), point(side * 4, 6.16), .32, .25, up=face)
            box(x, 3.42, 0, .46, 5.4, .52)
            with s.cell('SafetyYellow'):
                for z in (1, 5.76):
                    box(x, z, 0, .50, .28, .56)
                box(x, 3.45, .265, .09, 4.42, .04)
            with s.cell('LampGlow', mode='box'):
                box(x, 1.24, 0, .50, .10, .56)
                box(x, 5.52, 0, .50, .10, .56)
            M.collider_box(point(x, .15), (.96, 1, 1.10), rot=(right, (0, 0, 1), face))
            M.collider_box(point(x, 3.38), (.50, 5.46, .56), rot=(right, (0, 0, 1), face))

        # A pressed case with a raised centre, deep brass edge and inset navy face.
        edge = [(5.80, 6.10), (5.97, 6.27), (5.97, 7.36), (5.78, 7.55),
                (3.94, 7.55), (3.18, 8.69), (3.02, 8.77)]
        outline = edge + [(-x, z) for x, z in reversed(edge)]
        solid(outline, -.30, .22)
        with s.cell('Brass'):
            solid(outline, .21, .31)
        solid([(x * .984, 7.435 + .94 * (z - 7.435)) for x, z in outline], .30, .36)
        M.collider_box(point(0, 6.825), (11.88, 1.45, .60), rot=(right, (0, 0, 1), face))
        M.collider_box(point(0, 8.16), (6.98, 1.22, .60), rot=(right, (0, 0, 1), face))

        # Flank chequers echo the timing gantry. The two enamel pinstripes climb with the shoulders.
        for side in (-1, 1):
            with s.cell('PaintedWhiteMetal'):
                for row in range(3):
                    for col in range(row % 2, 5, 2):
                        box(side * (4.62 + col * .23), 6.72 + (row - 1) * .23, .38, .23, .23, .05)
            with s.cell('SafetyYellow'):
                solid([(side * x, z) for x, z in ((3.28, 7.26), (5.66, 7.26), (5.56, 7.38), (3.16, 7.38))], .35, .41)
            with s.cell('SafetyRed'):
                solid([(side * x, z) for x, z in ((3.12, 7.43), (3.70, 7.43), (3.01, 8.49), (2.87, 8.49))], .35, .41)
            with s.cell('BrushedSteel'):
                for z in (6.26, 7.27):
                    box(side * 2.65, z, -.33, 5.79, .10, .08)
                s.beam(point(side * 5.38, 6.29, -.355), point(side * 3.70, 7.26, -.355), .11, .08, up=face)

        # Brass returns, warm-white diffusers after sunset. Inset the clockwise profiles to give the
        # brass a 6 cm lip. Keep the whole inner face legible even when the viewer is low on the road.
        caps = []
        with s.cell('Brass'):
            for left, ch in zip((0, 10.1, 21.2, 31.3, 41.4), 'JAZZY'):
                profile = [((left - 25.7 + x + .22 * (z - 5)) * .103, 7.36 + z * .116) for x, z in LETTER[ch]]
                s.rings([[point(x, z, depth) for x, z in loop]
                         for loop, depth in ((profile, .35), (profile, .50), (inset(profile, -.06), .54))])
                s.bm.faces.ensure_lookup_table()
                caps.append(s.bm.faces[-1])
        s.cell_faces(caps, 'LampGlow', mode='box')
        with s.cell('LampGlow', mode='box'):
            text(s, 'PROVING GROUNDS', point(0, 6.415, .35), right, (0, 0, 1), .63, .10)

    nameplate(M, point(0, 6.97), lay.mul(face, -1), 5.94, 1.34, .29, .42)
