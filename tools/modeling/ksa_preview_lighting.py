"""Disposable Cycles material for direct sunlight in the isolated KSA studio.

Keep each material's original UVs, ORM channels and tangent-space normal. Replace
the Principled output with the direct GGX response evaluated in shader nodes.
The shader outputs radiance directly, so no light object or indirect bounce is needed.
"""

import math


def adapt_color(tree):
    """Use pow(UNORM, 2.2) on copies of color textures. Leave data maps untouched."""
    for node in list(tree.nodes):
        if node.type != 'TEX_IMAGE' or not node.image:
            continue
        if not node.image.name.endswith(('_Diffuse.png', '_Emissive.png')):
            continue
        sockets = [link.to_socket for link in node.outputs[0].links]
        node.image = node.image.copy()
        node.image.colorspace_settings.name = 'Non-Color'
        gamma = tree.nodes.new('ShaderNodeGamma')
        gamma.inputs[1].default_value = 2.2
        tree.links.new(node.outputs[0], gamma.inputs[0])
        for socket in sockets:
            tree.links.new(gamma.outputs[0], socket)


def direct_sun(material, contact, emission_scale=1.0, contact_distance=0.018):
    """Build the preview shader and return a node for setting the light direction per view."""
    if not material.use_nodes:
        material.use_nodes = True
        shader = next(node for node in material.node_tree.nodes if node.type == 'BSDF_PRINCIPLED')
        shader.inputs['Base Color'].default_value = material.diffuse_color
        shader.inputs['Metallic'].default_value = material.metallic
        shader.inputs['Roughness'].default_value = material.roughness
    tree = material.node_tree
    adapt_color(tree)

    def new(kind):
        return tree.nodes.new('ShaderNode' + kind)

    def feed(socket, value):
        if hasattr(value, 'node'):
            tree.links.new(value, socket)
        else:
            socket.default_value = value

    def scalar(op, x, y):
        node = new('Math')
        node.operation = op
        feed(node.inputs[0], x)
        feed(node.inputs[1], y)
        return node.outputs[0]

    def vector(op, x, y=None):
        node = new('VectorMath')
        node.operation = op
        feed(node.inputs[0], x)
        if y is not None:
            feed(node.inputs['Scale'] if op == 'SCALE' else node.inputs[1], y)
        return node.outputs[1 if op == 'DOT_PRODUCT' else 0]

    def scale(x, y):
        return vector('SCALE', x, y)

    def add(x, y):
        return scalar('ADD', x, y)

    def mul(x, y):
        return scalar('MULTIPLY', x, y)

    def div(x, y):
        return scalar('DIVIDE', x, y)

    def inv(x):
        return scalar('SUBTRACT', 1, x)

    def power(x, y):
        return scalar('POWER', x, y)

    def dot(x, y):
        return scalar('MINIMUM', 1, scalar('MAXIMUM', 0, vector('DOT_PRODUCT', x, y)))

    shader = next(node for node in tree.nodes if node.type == 'BSDF_PRINCIPLED')
    output = next(node for node in tree.nodes if node.type == 'OUTPUT_MATERIAL')

    def source(key):
        socket = shader.inputs[key]
        if socket.is_linked:
            return socket.links[0].from_socket
        value = socket.default_value
        return tuple(value)[:3] if socket.type in ('RGBA', 'VECTOR') else value

    color = source('Base Color')
    metal = source('Metallic')
    rough = source('Roughness')
    geometry_node = new('NewGeometry')
    normal = source('Normal') if shader.inputs['Normal'].is_linked else geometry_node.outputs['Normal']
    view = geometry_node.outputs['Incoming']
    axis = new('CombineXYZ')
    light = axis.outputs[0]
    half = vector('NORMALIZE', vector('ADD', view, light))
    nl, nv = dot(normal, light), dot(normal, view)
    nh, hv = dot(normal, half), dot(half, view)

    # GGX distribution, Schlick masking and Fresnel, following the KSA direct light model.
    alpha2 = power(rough, 4)
    k = mul(0.125, power(add(rough, 1), 2))

    def visibility(cosine):
        return div(cosine, add(k, mul(cosine, inv(k))))

    distribution = div(alpha2, mul(math.pi, power(inv(mul(mul(nh, nh), inv(alpha2))), 2)))
    geometry = mul(visibility(nl), visibility(nv))
    f0 = vector('ADD', scale((0.04,) * 3, inv(metal)), scale(color, metal))
    fresnel = vector('ADD', f0, scale(vector('SUBTRACT', (1,) * 3, f0), power(inv(hv), 5)))
    specular = scale(fresnel, div(mul(distribution, geometry), add(0.001, mul(4, mul(nl, nv)))))
    diffuse = scale(vector('MULTIPLY', color, vector('SUBTRACT', (1,) * 3, fresnel)), mul(inv(metal), 1 / math.pi))
    # Stock Sol is (9, 9, 9). Occlusion in the packed texture belongs to the indirect light term.
    result = scale(vector('ADD', diffuse, specular), mul(9, nl))
    if contact:
        ao = new('AmbientOcclusion')
        ao.samples = 6
        ao.inputs['Distance'].default_value = contact_distance
        result = scale(result, add(0.13, mul(0.87, power(ao.outputs['AO'], 2))))
    if emission_scale and shader.inputs['Emission Color'].is_linked:
        # The KSA status lamps use a scalar emission mask from the red channel.
        node = new('SeparateColor')
        feed(node.inputs[0], source('Emission Color'))
        result = vector('ADD', result, scale((1,) * 3, mul(emission_scale * 1.25**2.2, node.outputs[0])))

    emitted = new('Emission')
    feed(emitted.inputs[0], result)
    feed(output.inputs['Surface'], emitted.outputs[0])
    return axis


def preview_materials(meshes, contact, emission_scale=1.0, contact_distance=0.018):
    """Share each temporary shader between the placements using that source material."""
    copies, axes = {}, []
    for mesh in meshes:
        for index, source in enumerate(mesh.materials):
            if source is None:
                continue
            if source not in copies:
                copies[source] = source.copy()
                axes.append(direct_sun(copies[source], contact, emission_scale, contact_distance))
            mesh.materials[index] = copies[source]
    return axes
