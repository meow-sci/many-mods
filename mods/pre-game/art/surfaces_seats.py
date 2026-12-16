"""Surfaces of the rover seats (picked up by surfaces.py: SURFACES keyed '<Set>_<Surface>'), painted with the motors'
builder; the cloth adds its weave on top (fabric()).

Rover Seat: bare aluminium tube (brushed, rubbed bright on the edges), off-white to tan nylon webbing in a plain weave
with dust worked into it, a beige lap belt, a bright steel buckle, cast foot plates and hinges, steel bolts.
Bucket Seat: dark powder-coated tube and plinth (chipped to steel on the edges), black open mesh cloth (its holes as
texture: the game has no see-through), a black head pad, a dull orange harness, black lacing cord.

The weave's pitch is metres on the part; fabric() finds the atlas's scale from the meshes that wear the material, so the
pattern keeps its size whatever the packing does.
"""
import math

import bpy

from surfaces import linear
from surfaces_motors import BARE_AL, CAST_AL, STEEL_BOLT, build


def uv_per_metre(mat):
    """Atlas units per metre over every face that wears mat (one texel density across the set)."""
    a3 = a2 = 0.
    for o in bpy.data.objects:
        if o.type != 'MESH' or not o.data.uv_layers:
            continue
        slots = {i for i, s in enumerate(o.material_slots) if s.material == mat}
        if not slots:
            continue
        uv = o.data.uv_layers.active.data
        for poly in o.data.polygons:
            if poly.material_index in slots:
                pts = [uv[i].uv for i in poly.loop_indices]
                a2 += abs(sum(a.x * b.y - b.x * a.y for a, b in zip(pts, pts[1:] + pts[:1]))) / 2
                a3 += poly.area
    return math.sqrt(a2 / a3) if a3 else 1.


def fabric(mat, p):
    """The motors' builder, then a weave over it: 'plain' (over-under bumps of webbing) or 'mesh' (square holes)."""
    out = build(mat, p)
    n = out['nodes']
    scale = 1. / (uv_per_metre(mat) * p['pitch'])      # periods per atlas unit
    uv = n.new('SeparateXYZ', {0: n.new('TexCoord').outputs['UV']}).outputs
    a, b = n.mul(uv[0], scale), n.mul(uv[1], scale)
    # Baking takes one sample per texel, so the patterns are smooth waves (no sharp edges to alias), a period at least
    # four texels long.
    ca, cb = n.math('COSINE', n.mul(a, math.tau)), n.math('COSINE', n.mul(b, math.tau))
    if p['weave'] == 'plain':
        # Threads both ways, each rising where it passes over the other: a checker of soft bumps.
        weave = n.add(.5, n.mul(n.mul(ca, cb), .5))
        dark = n.mul(n.math('SUBTRACT', 1., weave), p.get('weave_dark', .25))
    else:
        # Square cells: the thread runs round each, the hole in the middle shows dark.
        cell = n.mul(n.add(.5, n.mul(ca, .5)), n.add(.5, n.mul(cb, .5)))
        hole = n.ramp(cell, .2, .7)
        weave = n.math('SUBTRACT', 1., hole)
        dark = n.mul(hole, p.get('weave_dark', .8))
    col = n.mix(dark, out['colours']['Diffuse'], linear(p.get('hole', '#050505')))
    shader = out['shader'].node
    n.t.links.new(col, shader.inputs['Base Color'])
    out['colours']['Diffuse'] = col
    bump = shader.inputs['Normal'].links[0].from_node
    old = bump.inputs['Height'].links[0].from_socket
    n.t.links.new(n.add(old, n.mul(weave, p.get('weave_depth', .0006))), bump.inputs['Height'])
    return out


NYLON = dict(base='#cfc5ad', alt='#bba987', metal=0., rough=.82, rough_var=.06, edge=0., dust=.55, film=.1,
             under='none', round=.0008, wear=.8, weave='plain', pitch=.014, weave_dark=.3, hole='#6e604a',
             weave_depth=.0005, builder=fabric)
BELT = dict(NYLON, base='#b3a78e', alt='#a39678', pitch=.013, weave_depth=.0004)
HARNESS = dict(NYLON, base='#a65a24', alt='#94501f', rough=.78, dust=.4, film=.08, pitch=.013, weave_dark=.25,
               hole='#4a2810', weave_depth=.0004)
MESH = dict(base='#2b2b2c', alt='#323233', metal=0., rough=.8, rough_var=.05, edge=0., dust=.45, film=.08, under='none',
            round=.001, wear=.7, weave='mesh', pitch=.016, weave_dark=.85, hole='#030303', weave_depth=-.0012,
            builder=fabric)
POWDER = dict(base='#2c2d2e', alt='#333436', metal=0., rough=.58, rough_var=.07, edge=.35, chips=.25, dust=.4, film=.06,
              under='steel')
PAD = dict(base='#232324', alt='#29292a', metal=0., rough=.7, rough_var=.08, edge=0., dust=.4, film=.07, under='none',
           round=.004, wear=.6, weave='plain', pitch=.014, weave_dark=.15, hole='#101010', weave_depth=.0002,
           builder=fabric)
LACE = dict(base='#1a1a1b', alt='#202021', metal=0., rough=.75, edge=0., dust=.4, film=.06, under='none', round=.0005)
BUCKLE = dict(STEEL_BOLT, base='#b4b6b9', alt='#a9abae', rough=.28, edge=.3, under='steel', round=.001)

SURFACES = {f'Seats_{k}': dict(v, builder=v.get('builder', build)) for k, v in {
    'Tube': dict(BARE_AL, machining='brushed', round=.002), 'Webbing': NYLON, 'Belt': BELT, 'Buckle': BUCKLE,
    'Foot': CAST_AL, 'Bolt': STEEL_BOLT, 'Frame': POWDER, 'Mesh': MESH, 'Pad': PAD, 'Harness': HARNESS,
    'Plinth': POWDER, 'Lace': LACE}.items()}
