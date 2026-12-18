"""Jazzy Proving Grounds. Navy entrance arch, raised foil letters and enamel direction plates."""
import math

import jazzy_letters
from kit import layout as lay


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


def gateway(M):
    """Over the cart spur, before the last streetlamp and map. X across, Z up, depth toward the arriving driver."""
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

    with M.piece('JazzyGate', 'Props', cell='PaintedBlueMetal', distance=500) as s:
        # Steel piers and knee braces, concrete shoes and ivory enamel collars.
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
            with s.cell('PaintedWhiteMetal'):
                for z in (1, 5.76):
                    box(x, z, 0, .50, .28, .56)
                for z in (1.24, 5.52):
                    box(x, z, 0, .50, .10, .56)
                box(x, 3.38, .26, .09, 4.18, .04)
            M.collider_box(point(x, .15), (.96, 1, 1.10), rot=(right, (0, 0, 1), face))
            M.collider_box(point(x, 3.38), (.50, 5.46, .56), rot=(right, (0, 0, 1), face))

        # Fold the navy face back into the case, with no separate trim or border.
        edge = [(5.80, 6.10), (5.97, 6.27), (5.97, 7.36), (5.78, 7.55),
                (3.94, 7.55), (3.18, 8.69), (3.02, 8.77)]
        outline = edge + [(-x, z) for x, z in reversed(edge)]
        s.rings([[point(x, z, depth) for x, z in outline] for depth in (-.30, .36)])
        M.collider_box(point(0, 6.825), (11.88, 1.45, .60), rot=(right, (0, 0, 1), face))
        M.collider_box(point(0, 8.16), (6.98, 1.22, .60), rot=(right, (0, 0, 1), face))

        with s.cell('BrushedSteel'):
            for side in (-1, 1):
                for z in (6.26, 7.27):
                    box(side * 2.65, z, -.33, 5.79, .10, .08)
                s.beam(point(side * 5.38, 6.29, -.355), point(side * 3.70, 7.26, -.355), .11, .08, up=face)

        with M.piece('JazzyLetters', 'CoreFoil', distance=500) as foil:
            jazzy_letters.build(s, foil, point)

    nameplate(M, point(0, 6.97), lay.mul(face, -1), 5.94, 1.34, .29, .42)
