"""Deterministic 64px PBR maps for the Flat Terminal part (Blender).

Five material sets: Charcoal and Beige bezel plastic, the dark screen glass, the red
orientation marker and the status light lens (which also gets an all-white emissive map: KSA
tints emissive texels with the part's status-light colour). Colour maps are sRGB; normal, ORM
and emissive maps are linear, AO/Roughness/Metallic in R/G/B.
"""
from pathlib import Path

import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
SIZE = 64

# name: (base colour, roughness, metallic, grain strength)
FINISHES = {
    'Charcoal': ((.055, .058, .062), .58, 0.0, .006),
    'Beige': ((.70, .645, .54), .52, 0.0, .006),
    'Screen': ((.010, .013, .014), .14, 0.0, .0),
    'Red': ((.78, .05, .04), .45, 0.0, .004),
    'Led': ((.06, .05, .05), .18, 0.0, .0),
}
EMISSIVE = {'Led'}


def image(name, pixels, data=False):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    height, width, _ = pixels.shape
    img = bpy.data.images.new(name, width=width, height=height, alpha=True)
    img.colorspace_settings.name = 'Non-Color'
    img.pixels.foreach_set(pixels.astype(np.float32).ravel())
    img.filepath_raw = str(ROOT / 'Textures' / (name + '.png'))
    img.file_format = 'PNG'
    img.save()
    path = img.filepath_raw
    bpy.data.images.remove(img)
    img = bpy.data.images.load(path, check_existing=False)
    img.name = name
    img.colorspace_settings.name = 'Non-Color' if data else 'sRGB'
    return img


def materials():
    (ROOT / 'Textures').mkdir(exist_ok=True)
    rng = np.random.default_rng(20261206)
    grain = rng.normal(0, 1, (SIZE, SIZE))
    result = {}
    for name, (rgb, rough, metal, strength) in FINISHES.items():
        g = grain * strength
        color = np.ones((SIZE, SIZE, 4))
        color[:, :, :3] = np.clip(np.array(rgb) * (1 + 4 * g[:, :, None]), 0, 1)
        normal = np.ones_like(color)
        normal[:, :, :3] = [.5, .5, 1]
        # A faint moulded-plastic stipple; the glass stays optically flat.
        normal[:, :, 0] += g * 3
        normal[:, :, 1] += np.roll(g, 1, axis=0) * 3
        orm = np.ones_like(color)
        orm[:, :, 1] = rough + g * 2
        orm[:, :, 2] = metal
        sets = [('Diffuse', color, False), ('Normal', normal, True), ('ORM', orm, True)]
        if name in EMISSIVE:
            sets.append(('Emissive', np.ones_like(color), True))
        maps = [image('purrTTY_FlatTerminal_' + name + '_' + suffix, pixels, linear)
                for suffix, pixels, linear in sets]
        mat = bpy.data.materials.get('purrTTY_FlatTerminal_' + name) or \
            bpy.data.materials.new('purrTTY_FlatTerminal_' + name)
        mat.use_nodes = True
        mat.use_backface_culling = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        nodes.clear()
        shader = nodes.new('ShaderNodeBsdfPrincipled')
        out = nodes.new('ShaderNodeOutputMaterial')
        links.new(shader.outputs['BSDF'], out.inputs['Surface'])
        for i, img in enumerate(maps):
            tex = nodes.new('ShaderNodeTexImage')
            tex.image = img
            if i == 0:
                links.new(tex.outputs['Color'], shader.inputs['Base Color'])
            elif i == 1:
                node = nodes.new('ShaderNodeNormalMap')
                links.new(tex.outputs['Color'], node.inputs['Color'])
                links.new(node.outputs['Normal'], shader.inputs['Normal'])
            elif i == 3:
                # Preview only: KSA replaces this with the status colour (red off, green on).
                shader.inputs['Emission Color'].default_value = (.05, 1, .1, 1)
                shader.inputs['Emission Strength'].default_value = 4
            else:
                node = nodes.new('ShaderNodeSeparateColor')
                links.new(tex.outputs['Color'], node.inputs['Color'])
                links.new(node.outputs['Green'], shader.inputs['Roughness'])
                links.new(node.outputs['Blue'], shader.inputs['Metallic'])
        result[name] = mat
    return result
