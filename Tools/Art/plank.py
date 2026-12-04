"""Build the carryable bridge planks that cross the spiked pits, and bake their wood in the game's palette.

Run from BuildArt.ps1 -Target Models, or inside a running Blender: exec this file and call build(fresh=False)
to build the planks in a new scene without touching the open one.

Three boards side by side rest on cross battens. Iron straps hold them near the ends and at every batten.
The wood is one seamless tile: one board across, BOARD_TILE metres along the grain. It is baked from a procedural
shader into PlankWood_Base.png and PlankWood_Normal.png beside the FBX.
"""

from math import cos, pi, sin, tau
from pathlib import Path
import sys

import bmesh
import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
from geometry import PALETTE, ROOT, clear, export, material

OUTPUT = ROOT / 'Game/Assets/MeowArt/Models'
LENGTHS = (3.2, 5.2, 6.0, 6.8)     # Metres: the floors' pits are 2.15, 3.95-4.15 and 5.65 m across.
WIDTH = .62                        # Three boards and two seams.
BOARD = .2
BOARD_THICK = .09
BATTEN_THICK = .05                 # Below the boards; the plank is BOARD_THICK + BATTEN_THICK tall.
BATTEN_WIDE = .12
STRAP_WIDE = .07
STRAP_THICK = .008
BOARD_TILE = 1.6                   # Metres of grain in one texture tile along the board.
TEXTURE = (512, 2048)


def srgb(code, scale=1.0):
    rgb = [min(1.0, int(code[i:i + 2], 16) / 255 * scale) for i in (1, 3, 5)]
    return tuple(((v + .055) / 1.055) ** 2.4 if v > .04045 else v / 12.92 for v in rgb) + (1.0,)


# ---------------------------------------------------------------- wood texture

def wood_nodes(tree, uv):
    """A seamless board: soft rings along the grain, slow meanders, a few knots and worn edges."""
    nodes, links = tree.nodes, tree.links

    def node(kind, **values):
        n = nodes.new(kind)
        for key, value in values.items():
            setattr(n, key, value)
        return n

    def math(op, *values, clamp=False):
        n = node('ShaderNodeMath', operation=op, use_clamp=clamp)
        for slot, value in enumerate(values):
            if isinstance(value, (int, float)):
                n.inputs[slot].default_value = value
            else:
                links.new(value, n.inputs[slot])
        return n.outputs[0]

    split = node('ShaderNodeSeparateXYZ')
    links.new(uv, split.inputs[0])
    u, v = split.outputs[0], split.outputs[1]
    # Metres across the board, and the length of the tile wrapped round a circle so the grain repeats seamlessly.
    radius = BOARD_TILE / tau
    across = math('MULTIPLY', u, BOARD)
    angle = math('MULTIPLY', v, tau)
    ring_y = math('MULTIPLY', math('COSINE', angle), radius)
    ring_z = math('MULTIPLY', math('SINE', angle), radius)

    def point(x, y_scale, z_scale=None):
        n = node('ShaderNodeCombineXYZ')
        links.new(x, n.inputs[0])
        links.new(math('MULTIPLY', ring_y, y_scale), n.inputs[1])
        links.new(math('MULTIPLY', ring_z, z_scale if z_scale is not None else y_scale), n.inputs[2])
        return n.outputs[0]

    def noise(vector, scale, detail, roughness=.55):
        n = node('ShaderNodeTexNoise')
        n.noise_dimensions = '3D'
        n.inputs['Scale'].default_value = scale
        n.inputs['Detail'].default_value = detail
        n.inputs['Roughness'].default_value = roughness
        links.new(vector, n.inputs['Vector'])
        return n.outputs['Fac']

    # The grain meanders slowly along the board and a little across it; rings vary in width.
    meander = noise(point(across, .5), 1.6, 4)
    wobble = noise(point(math('MULTIPLY', across, 3.0), .9), 3.5, 2)
    phase = math('ADD', math('MULTIPLY', across, 24.0), math('MULTIPLY', meander, 4.0))
    phase = math('ADD', phase, math('MULTIPLY', wobble, 1.1))
    rings = math('MULTIPLY_ADD', math('SINE', math('MULTIPLY', phase, tau)), .5, .5)
    # Thin dark late-wood lines on top of the soft rings.
    late = math('POWER', rings, 7.0)
    # Long fibres along the board.
    fibres = noise(point(math('MULTIPLY', across, 9.0), .07), 14.0, 8, .72)
    # Two or three knots per tile, with a dark rim.
    voronoi = node('ShaderNodeTexVoronoi')
    voronoi.voronoi_dimensions = '3D'
    voronoi.inputs['Scale'].default_value = 2.1
    links.new(point(math('MULTIPLY', across, 1.3), 1.0), voronoi.inputs['Vector'])
    distance = voronoi.outputs['Distance']
    knot = math('SUBTRACT', 1.0, math('DIVIDE', distance, .13), clamp=True)
    knot = math('POWER', knot, 1.6)
    # Worn, darker edges where the boards meet.
    edge = math('MINIMUM', math('DIVIDE', u, .14, clamp=True), math('DIVIDE', math('SUBTRACT', 1.0, u), .14, clamp=True))
    edge = math('POWER', math('MINIMUM', edge, 1.0), .7)
    patches = noise(point(across, .3), 1.3, 3)

    grain = math('ADD', math('MULTIPLY', rings, .5), math('MULTIPLY', fibres, .5))
    grain = math('SUBTRACT', grain, math('MULTIPLY', late, .35), clamp=True)
    grain = math('SUBTRACT', grain, math('MULTIPLY', knot, .8), clamp=True)
    ramp = node('ShaderNodeValToRGB')
    elements = ramp.color_ramp.elements
    elements[0].position, elements[0].color = .1, srgb(PALETTE['Pine'][0], .5)
    elements[1].position, elements[1].color = .9, srgb(PALETTE['Pine'][0], 1.28)
    middle = elements.new(.5)
    middle.color = srgb(PALETTE['Pine'][0], 1.0)
    links.new(grain, ramp.inputs['Fac'])
    # Darken the edges and wander the tone a little, like the painted surfaces of the game.
    shade = math('MULTIPLY', math('MULTIPLY_ADD', edge, .45, .55), math('MULTIPLY_ADD', patches, .3, .85))
    tint = node('ShaderNodeMix', data_type='RGBA', blend_type='MULTIPLY')
    tint.inputs['Factor'].default_value = 1.0
    links.new(ramp.outputs['Color'], tint.inputs[6])
    gray = node('ShaderNodeCombineColor')
    for i in range(3):
        links.new(shade, gray.inputs[i])
    links.new(gray.outputs[0], tint.inputs[7])
    height = math('ADD', math('MULTIPLY', rings, .25), math('MULTIPLY', fibres, .5))
    height = math('SUBTRACT', math('MULTIPLY', height, edge), math('ADD', math('MULTIPLY', knot, .3), math('MULTIPLY', late, .15)))
    return tint.outputs[2], height


def bake_wood():
    """Bake the base colour and the tangent-space normal of one board tile."""
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 4
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 0, -50))
    plane = bpy.context.active_object
    plane.name = 'Plank wood bake'
    mat = bpy.data.materials.new('PlankWoodBake')
    tree = mat.node_tree
    shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
    coords = tree.nodes.new('ShaderNodeTexCoord')
    color, height = wood_nodes(tree, coords.outputs['UV'])
    tree.links.new(color, shader.inputs['Base Color'])
    bump = tree.nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = .7
    bump.inputs['Distance'].default_value = .02
    tree.links.new(height, bump.inputs['Height'])
    tree.links.new(bump.outputs['Normal'], shader.inputs['Normal'])
    plane.data.materials.append(mat)
    results = {}
    for name, kind in (('Base', 'DIFFUSE'), ('Normal', 'NORMAL')):
        image = bpy.data.images.new(f'PlankWood_{name}', *TEXTURE, alpha=False)
        image.colorspace_settings.name = 'sRGB' if name == 'Base' else 'Non-Color'
        target = tree.nodes.new('ShaderNodeTexImage')
        target.image = image
        tree.nodes.active = target
        bpy.ops.object.select_all(action='DESELECT')
        plane.select_set(True)
        bpy.context.view_layer.objects.active = plane
        if kind == 'DIFFUSE':
            bpy.ops.object.bake(type='DIFFUSE', pass_filter={'COLOR'}, margin=0)
        else:
            bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT', margin=0)
        image.filepath_raw = str(OUTPUT / f'PlankWood_{name}.png')
        image.file_format = 'PNG'
        image.save()
        tree.nodes.remove(target)
        results[name] = image
    bpy.data.objects.remove(plane)
    return results


def wood_material(images):
    mat = bpy.data.materials.get('PlankWood') or bpy.data.materials.new('PlankWood')
    tree = mat.node_tree
    tree.nodes.clear()
    out = tree.nodes.new('ShaderNodeOutputMaterial')
    shader = tree.nodes.new('ShaderNodeBsdfPrincipled')
    shader.inputs['Roughness'].default_value = .8
    tree.links.new(shader.outputs[0], out.inputs[0])
    base = tree.nodes.new('ShaderNodeTexImage')
    base.image = images['Base']
    tree.links.new(base.outputs['Color'], shader.inputs['Base Color'])
    normal_image = tree.nodes.new('ShaderNodeTexImage')
    normal_image.image = images['Normal']
    normal_map = tree.nodes.new('ShaderNodeNormalMap')
    tree.links.new(normal_image.outputs['Color'], normal_map.inputs['Color'])
    tree.links.new(normal_map.outputs['Normal'], shader.inputs['Normal'])
    mat.diffuse_color = srgb(PALETTE['Pine'][0])
    return mat


# ---------------------------------------------------------------- geometry

class Builder:
    """Boxes with per-face UVs. Wood faces map one board across u and BOARD_TILE metres along v."""

    def __init__(self, name):
        self.name = name
        self.model = bmesh.new()
        self.uv = self.model.loops.layers.uv.new('UVMap')
        self.slots = []

    def slot(self, name):
        if name not in self.slots:
            self.slots.append(name)
        return self.slots.index(name)

    def box(self, center, size, surface, grain_axis=1, shift=0.0, bevel=0.0):
        cx, cy, cz = center
        hx, hy, hz = (s / 2 for s in size)
        verts = [self.model.verts.new((cx + x * hx, cy + y * hy, cz + z * hz))
                 for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        index = lambda x, y, z: verts[(x > 0) * 4 + (y > 0) * 2 + (z > 0)]
        quads = [((-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)),        # top
                 ((-1, 1, -1), (1, 1, -1), (1, -1, -1), (-1, -1, -1)),    # bottom
                 ((1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)),        # +x
                 ((-1, 1, -1), (-1, -1, -1), (-1, -1, 1), (-1, 1, 1)),    # -x
                 ((-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)),        # +y
                 ((1, -1, -1), (1, -1, 1), (-1, -1, 1), (-1, -1, -1))]    # -y
        material_index = self.slot(surface)
        across_axis = 0 if grain_axis == 1 else 1
        span = size[across_axis]
        for quad in quads:
            face = self.model.faces.new([index(*corner) for corner in quad])
            face.material_index = material_index
            face.smooth = False
            normal = max(range(3), key=lambda i: abs(sum(c[i] for c in quad)))
            for loop in face.loops:
                co = loop.vert.co
                local = (co.x - cx, co.y - cy, co.z - cz)
                along = (co.x, co.y, co.z)[grain_axis] / BOARD_TILE + shift
                if normal == 2:            # Top and bottom: across the board, along the grain.
                    u = local[across_axis] / span + .5
                elif normal == grain_axis:  # End grain: a small patch of the tile.
                    u, along = local[across_axis] / span + .5, local[2] / BOARD_TILE + shift
                else:                       # Long sides: the board's thickness across u.
                    u = local[2] / max(size[2], .001) * (size[2] / BOARD) + .5
                loop[self.uv].uv = (u, along)
        return self

    def finish(self):
        data = bpy.data.meshes.new(self.name)
        self.model.to_mesh(data)
        self.model.free()
        for name in self.slots:
            data.materials.append(bpy.data.materials[name])
        result = bpy.data.objects.new(self.name, data)
        bpy.context.collection.objects.link(result)
        return result


def plank(length):
    name = f'Plank{round(length * 10):02d}'
    build = Builder(name)
    top = BATTEN_THICK + BOARD_THICK
    board_z = BATTEN_THICK + BOARD_THICK / 2
    seam = (WIDTH - 3 * BOARD) / 2
    for i, x in enumerate((-(BOARD + seam), 0.0, BOARD + seam)):
        # Each board shows another stretch of the grain and is a few millimetres shorter or longer.
        trim = (.0, .035, .015)[i]
        build.box((x, 0, board_z), (BOARD, length - trim, BOARD_THICK), 'PlankWood', 1, shift=i * .37)
    # Battens under the boards, one near each end and about every metre and a half between.
    count = max(2, round((length - .7) / 1.5) + 1)
    first = length / 2 - .35
    battens = [first - i * (2 * first) / (count - 1) for i in range(count)]
    for k, y in enumerate(battens):
        build.box((0, y, BATTEN_THICK / 2), (WIDTH - .04, BATTEN_WIDE, BATTEN_THICK), 'PlankWood', 0, shift=.21 * k)
    # Iron straps over the boards above every batten, wrapped down both long sides, with a nail in each board.
    for y in battens:
        build.box((0, y, top + STRAP_THICK / 2), (WIDTH + 2 * STRAP_THICK, STRAP_WIDE, STRAP_THICK), 'Ink')
        for side in (-1, 1):
            build.box((side * (WIDTH / 2 + STRAP_THICK / 2), y, top - BOARD_THICK / 2),
                      (STRAP_THICK, STRAP_WIDE, BOARD_THICK + STRAP_THICK), 'Ink')
        for x in (-(BOARD + seam), 0.0, BOARD + seam):
            build.box((x, y, top + STRAP_THICK + .006), (.026, .026, .012), 'Rivet')
    result = build.finish()
    result['length'] = length
    return result


def build(fresh=True):
    if fresh:
        clear()
    else:
        scene = bpy.data.scenes.new('MeowDeep Plank')
        bpy.context.window.scene = scene
    OUTPUT.mkdir(parents=True, exist_ok=True)
    images = bake_wood()
    wood_material(images)
    for name in ('Ink', 'Rivet'):
        material(name)
    planks = [plank(length) for length in LENGTHS]
    export(OUTPUT / 'Plank.fbx', planks)
    # Spread them out for a look in the viewport.
    for i, item in enumerate(planks):
        item.location = (i * 1.2, 0, 0)
    return planks


if __name__ == '__main__':
    build()
