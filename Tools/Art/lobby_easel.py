"""Author the lobby tripod and its stretched canvas in metres, facing Blender -Y."""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Quaternion, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from geometry import ROOT, clear, export, save_source

OUT = ROOT / "Game/Assets/MeowdeepLobby"
MODEL = ROOT / "Game/Assets/MeowArt/Resources/MeowDeep/GuildEasel.fbx"
TILT = math.radians(8)
W, H, MID = 1.34, 1.37, 1.31


def surface(name, image_path):
    mat = bpy.data.materials.new(name)
    nodes = mat.node_tree.nodes
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(str(image_path))
    shader = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    mat.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
    shader.inputs['Roughness'].default_value = .88
    return mat


def billet(name, center, size, rotation, material, canvas=False):
    bpy.ops.mesh.primitive_cube_add(size=1)
    ob = bpy.context.object
    ob.name = name
    ob.data.materials.append(material)
    uv = ob.data.uv_layers.active.data
    for poly in ob.data.polygons:
        for li in poly.loop_indices:
            p = ob.data.vertices[ob.data.loops[li].vertex_index].co
            along = max(range(3), key=lambda ax: size[ax])
            across = next(ax for ax in range(3) if ax != along and abs(poly.normal[ax]) < .5)
            if canvas and poly.normal.y < -.9:
                uv[li].uv = (p.x + .5, p.z + .5)
            elif canvas:
                flat = [ax for ax in range(3) if abs(poly.normal[ax]) < .5]
                uv[li].uv = (.013 + .014*p[flat[0]], .013 + .014*p[flat[1]])
            else:
                length = along if abs(poly.normal[along]) < .5 else next(
                    ax for ax in range(3) if ax != across and abs(poly.normal[ax]) < .5)
                # Long-grain timber island of the workshop furniture atlas.
                uv[li].uv = ((316 + 4*p[across]) / 600, (174 + 126*p[length]) / 600)
    for v in ob.data.vertices:
        v.co = Vector(center) + rotation @ Vector([v.co[i] * size[i] for i in range(3)])
    mod = ob.modifiers.new("Soft planed edges", 'BEVEL')
    mod.width = .007 if canvas else .009
    mod.segments = 2
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return ob


def build():
    clear()
    wood = surface("M_Workshop", OUT / "T_Workshop_BaseColor.png")
    linen = surface("GuildCanvas", OUT / "EaselCanvas.png")
    tilt = Quaternion((1, 0, 0), -TILT)
    def panel(x, y, h):
        return Vector((0, 0, MID)) + tilt @ Vector((x, y, h))
    def rail(name, a, b, width, depth):
        a, b = Vector(a), Vector(b)
        axis = b - a
        return billet(name, (a+b)/2, (width, depth, axis.length),
                      Vector((0,0,1)).rotation_difference(axis), wood)
    parts = []
    for side in (-1, 1):
        parts.append(rail("Splayed foot", (side*.51, -.15, .0121), panel(side*.105, .074, .81), .097, .078))
    parts.append(rail("Hinged backstay", (0, .64, .015), panel(0, .135, .66), .089, .076))
    parts.append(billet("Front stretcher", panel(0, .083, -.86), (.87, .10, .072), tilt, wood))
    parts.append(billet("Central mast", panel(0, .084, .015), (.11, .082, 1.69), tilt, wood))
    parts.append(billet("Lower ledge", panel(0, -.013, -H/2-.025), (W+.14, .17, .075), tilt, wood))
    parts.append(billet("Stretched linen", panel(0, 0, 0), (W, .062, H), tilt, linen, True))
    parts.append(billet("Top clamp", panel(0, -.012, H/2+.014), (.29, .136, .064), tilt, wood))
    bpy.ops.object.select_all(action='SELECT')
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.object
    ob.name = ob.data.name = 'GuildEasel'
    export(MODEL, [ob])
    save_source('GuildEasel')
    return ob


if __name__ == '__main__':
    build()

