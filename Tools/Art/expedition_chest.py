"""Bake a hinged prop from the artist's F01_chest_0792 in the game's Floor01 FBX."""

from collections import Counter
from pathlib import Path
import sys

import bmesh
import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from geometry import Mesh, ROOT, clear, export

SOURCE = 'F01_chest_0792'
SCALE = .66


def mesh_part(source, name, moving, seam, transform_point, origin, interior=None):
    data = source.data.copy()
    data.name = name
    model = bmesh.new()
    model.from_mesh(data)
    bmesh.ops.triangulate(model, faces=list(model.faces))
    model.normal_update()

    def on_lid(face):
        height = face.calc_center_median().z
        return height > seam + .004 or abs(height - seam) <= .004 and face.normal.z < 0

    bmesh.ops.delete(model, geom=[face for face in model.faces if on_lid(face) != moving], context='FACES')
    for vertex in model.verts:
        point = transform_point(vertex.co)
        if interior is not None:
            point = interior.lerp(point, .978)
        vertex.co = point - origin
    if interior is not None:
        bmesh.ops.reverse_faces(model, faces=list(model.faces))
    model.normal_update()
    model.to_mesh(data)
    model.free()
    if len(data.polygons) == 0:
        raise ValueError(f'{SOURCE}: no faces for {name}')
    result = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(result)
    result.location = origin
    return result


def build():
    clear()
    floor = ROOT / 'Game/Assets/MeowdeepLocations/Models/Floor01.fbx'
    bpy.ops.import_scene.fbx(filepath=str(floor), use_anim=False)
    source = bpy.data.objects[SOURCE]
    vertices = [v.co.copy() for v in source.data.vertices]
    x0, y0, bottom = (min(v[i] for v in vertices) for i in range(3))
    x1, y1, top = (max(v[i] for v in vertices) for i in range(3))
    center_x, center_y = (x0 + x1) / 2, (y0 + y1) / 2
    candidates = [v.z for v in vertices if bottom + .35 * (top - bottom) < v.z < bottom + .8 * (top - bottom)]
    peak = Counter(int(height / .005) for height in candidates).most_common(1)[0][0]
    seam_heights = [height for height in candidates if int(height / .005) == peak]
    seam = sum(seam_heights) / len(seam_heights)
    wall = [v for v in vertices if bottom + .25 * (seam - bottom) < v.z < seam - .01]
    ends = [v for v in wall if abs(v.x - center_x) > (x1 - x0) * .25]
    center = [v for v in wall if abs(v.x - center_x) < (x1 - x0) * .12]
    low, high = min(v.y for v in ends), max(v.y for v in ends)
    # The lock identifies the front. Point it towards Blender +Y, which becomes Unity -Z.
    sign = 1 if max(v.y for v in center) - high >= low - min(v.y for v in center) else -1

    def local(v):
        return Vector(((v.x - center_x) * sign, (v.y - center_y) * sign, v.z - bottom)) * SCALE

    seam_height = (seam - bottom) * SCALE
    seam_points = [local(v) for v in vertices if abs(v.z - seam) < .012]
    width = (x1 - x0) * SCALE

    # The rear seam of this source slopes across the width. Fit the hinge to its two bearing points.
    def rear_bearing(start, end):
        edge = min((p for p in seam_points if width * start <= p.x <= width * end), key=lambda p: p.y)
        return Vector((edge.x, edge.y, seam_height))

    left = rear_bearing(-.33, -.24)
    right = rear_bearing(.14, .25)
    pivot = (left + right) / 2
    body = mesh_part(source, 'ChestBody', False, seam, local, Vector())
    lid = mesh_part(source, 'ChestLid', True, seam, local, pivot)

    # The inside follows the uneven shape and the atlas of the actual boards.
    near, far = sorted(((low - center_y) * sign * SCALE, (high - center_y) * sign * SCALE))
    cavity_center = (near + far) / 2
    body_lining = mesh_part(source, 'ChestBodyLining', False, seam, local, Vector(), Vector((0, cavity_center, .16)))
    lid_lining = mesh_part(source, 'ChestLidLining', True, seam, local, pivot, Vector((0, cavity_center, pivot.z)))
    inner_floor = .081
    board = Mesh()
    board.box((0, cavity_center, inner_floor - .008), (.55, .40, .016), 'Pine', .008)
    floor_board = board.obj('ChestFloorBoard')
    floor_board.modifiers.new('Export triangles', 'TRIANGULATE')
    contents = bpy.data.objects.new('ChestContents', None)
    bpy.context.collection.objects.link(contents)
    contents.location = (0, cavity_center, inner_floor + .018)
    hinge_right = bpy.data.objects.new('ChestHingeRight', None)
    bpy.context.collection.objects.link(hinge_right)
    hinge_right.location = right
    export(ROOT / 'Game/Assets/MeowArt/Models/ExpeditionChest.fbx',
           [body, lid, body_lining, lid_lining, floor_board, contents, hinge_right])


if __name__ == '__main__':
    build()
