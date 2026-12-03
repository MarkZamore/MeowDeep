"""Small mesh-authoring primitives shared by the environment and character generators."""
import json
import math
from pathlib import Path
import bpy
from mathutils import Vector

from art_paths import artist_root

ROOT = Path(__file__).resolve().parents[2]
SURFACES = ROOT / "Game/Assets/MeowArt/Surfaces"
PALETTE = json.loads(Path(__file__).with_name("palette.json").read_text())

def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0

def material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    code, kind = PALETTE[name]
    rgb = [int(code[i:i+2], 16) / 255 for i in (1, 3, 5)]
    rgb = [((v + .055) / 1.055) ** 2.4 if v > .04045 else v / 12.92 for v in rgb]
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1)
    tree = mat.node_tree
    shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = (*rgb, 1)
    shader.inputs['Roughness'].default_value = .48 if kind == 'metal' else .78
    shader.inputs['Metallic'].default_value = .53 if kind == 'metal' else .02
    if kind == 'glow':
        shader.inputs['Emission Color'].default_value = (*rgb, 1)
        shader.inputs['Emission Strength'].default_value = 2.6
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(SURFACES / (name + ".png")), check_existing=True)
    tex.location = (-320, 100)
    tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
    return mat

class Mesh:
    def __init__(self):
        self.vertices, self.faces, self.surfaces, self.rounded = [], [], [], []

    def piece(self, points, faces, mat, smooth=False):
        start = len(self.vertices)
        self.vertices.extend([tuple(p) for p in points])
        for f in faces:
            self.faces.append(tuple(start + i for i in f))
            self.surfaces.append(mat)
            self.rounded.append(smooth)

    def box(self, center, dims, mat, bevel=0):
        x, y, z = center
        w, d, h = [v / 2 for v in dims]
        c = min(bevel, w * .5, d * .5, h * .5)
        if c:
            xy = [(-w+c,-d),(w-c,-d),(w,-d+c),(w,d-c),(w-c,d),(-w+c,d),(-w,d-c),(-w,-d+c)]
        else:
            xy = [(-w,-d),(w,-d),(w,d),(-w,d)]
        count = len(xy)
        points = [(x+a, y+b, z+k) for k in (-h,h) for a,b in xy]
        faces = [tuple(reversed(range(count))), tuple(range(count,2*count))]
        faces += [(i,(i+1)%count,(i+1)%count+count,i+count) for i in range(count)]
        self.piece(points, faces, mat)

    def rod(self, a, b, radius, mat, sides=10, end=None):
        a, b = Vector(a), Vector(b)
        axis = (b-a).normalized()
        u = axis.cross(Vector((0,0,1)) if abs(axis.z)<.9 else Vector((0,1,0))).normalized()
        v = axis.cross(u)
        points = []
        for origin, r in ((a,radius),(b,radius if end is None else end)):
            for i in range(sides):
                angle = math.tau * i / sides
                points.append(origin + r * (math.cos(angle)*u+math.sin(angle)*v))
        faces = [tuple(reversed(range(sides))), tuple(range(sides,2*sides))]
        faces += [(i,(i+1)%sides,(i+1)%sides+sides,i+sides) for i in range(sides)]
        self.piece(points,faces,mat)

    def oval(self, pos, radii, mat, seg=16, rings=9):
        x,y,z = pos
        a,b,c = radii
        points = [(x,y,z-c)]
        for j in range(1,rings):
            lat = -math.pi*.5+math.pi*j/rings
            for i in range(seg):
                lon=math.tau*i/seg
                points.append((x+a*math.cos(lon)*math.cos(lat),y+b*math.sin(lon)*math.cos(lat),z+c*math.sin(lat)))
        points.append((x,y,z+c))
        faces=[]
        for i in range(seg):
            nxt=(i+1)%seg
            faces.append((0,1+nxt,1+i))
            for j in range(rings-2):
                ix=1+j*seg
                faces.append((ix+i,ix+nxt,ix+seg+nxt,ix+seg+i))
            top=1+(rings-2)*seg
            faces.append((top+i,top+nxt,len(points)-1))
        self.piece(points,faces,mat,True)

    def obj(self, name):
        data=bpy.data.meshes.new(name)
        data.from_pydata(self.vertices,[],self.faces)
        data.update()
        ids=list(dict.fromkeys(self.surfaces))
        for s in ids: data.materials.append(material(s))
        uv=data.uv_layers.new(name="Surface")
        for p,s,smooth in zip(data.polygons,self.surfaces,self.rounded):
            p.material_index=ids.index(s)
            p.use_smooth=smooth
            axis=max(range(3),key=lambda i: abs(p.normal[i]))
            projection=((1,2),(0,2),(0,1))[axis]
            for loop in p.loop_indices:
                co=data.vertices[data.loops[loop].vertex_index].co
                uv.data[loop].uv=(co[projection[0]]*.8,co[projection[1]]*.8)
        ob=bpy.data.objects.new(name,data)
        bpy.context.collection.objects.link(ob)
        return ob

def export(path, objects, animated=False):
    path.parent.mkdir(parents=True,exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects: ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,axis_forward='-Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,bake_anim=animated,
        bake_anim_use_all_actions=False,bake_anim_use_nla_strips=True,bake_anim_simplify_factor=0,
        use_custom_props=False,path_mode='RELATIVE',mesh_smooth_type='FACE')

def save_source(name):
    path=artist_root(ROOT) / 'Meowdeep' / (name+'.blend')
    path.parent.mkdir(parents=True,exist_ok=True)
    for img in bpy.data.images:
        if img.source=='FILE' and img.has_data: img.pack()
    bpy.ops.wm.save_as_mainfile(filepath=str(path),compress=True)
