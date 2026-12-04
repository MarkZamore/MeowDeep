"""Render orthographic studies of the shipped kits for the design atlas."""
import math
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from mathutils import Vector
from art_paths import artist_root, artifact_models

from geometry import ROOT,clear
destination=ROOT/"Build/Checks/ArtStudies"
destination.mkdir(parents=True,exist_ok=True)

def append_source(stem):
    with bpy.data.libraries.load(str(artist_root(ROOT)/"Meowdeep"/(stem+".blend"))) as (src,dst):
        dst.objects=src.objects
    return {ob.name.split(".")[0]:ob for ob in dst.objects if ob}

def place(src,pos,yaw=0):
    ob=src.copy();bpy.context.collection.objects.link(ob)
    ob.location=pos;ob.rotation_euler.z=yaw
    return ob

def apply_artifact_material(model, path):
    # The artist ships the PBR maps separately from the FBX.
    tree = model.data.materials[0].node_tree
    shader = next(node for node in tree.nodes if node.type == "BSDF_PRINCIPLED")

    def texture(suffix, data=False):
        node = tree.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(path.with_name(f"{path.stem}_{suffix}.png")))
        if data:
            node.image.colorspace_settings.name = "Non-Color"
        return node

    tree.links.new(texture("BaseColor").outputs["Color"], shader.inputs["Base Color"])
    normal = tree.nodes.new("ShaderNodeNormalMap")
    tree.links.new(texture("Normal", True).outputs["Color"], normal.inputs["Color"])
    tree.links.new(normal.outputs["Normal"], shader.inputs["Normal"])
    packed = texture("MetallicSmoothness", True)
    packed.image.alpha_mode = "CHANNEL_PACKED"
    split = tree.nodes.new("ShaderNodeSeparateColor")
    tree.links.new(packed.outputs["Color"], split.inputs["Color"])
    tree.links.new(split.outputs["Red"], shader.inputs["Metallic"])
    invert = tree.nodes.new("ShaderNodeMath")
    invert.operation = "SUBTRACT"
    invert.inputs[0].default_value = 1
    tree.links.new(packed.outputs["Alpha"], invert.inputs[1])
    tree.links.new(invert.outputs[0], shader.inputs["Roughness"])
    emission = {"Anchor": 1, "Eye": 1, "Furnace": 2}.get(path.stem, 0)
    if emission:
        tree.links.new(texture("Emission").outputs["Color"], shader.inputs["Emission Color"])
        shader.inputs["Emission Strength"].default_value = emission

def light(pos,energy,color,diameter,at):
    l=bpy.data.lights.new("Softbox","AREA")
    l.energy=energy;l.color=color;l.shape="DISK";l.size=diameter
    ob=bpy.data.objects.new("Softbox",l);bpy.context.collection.objects.link(ob)
    ob.location=pos;ob.rotation_euler=(Vector(at)-ob.location).to_track_quat("-Z","Y").to_euler()

def scene(name,pos,at,scale,wide):
    sc=bpy.context.scene
    w=bpy.data.worlds.new("Paper sky");sc.world=w;w.use_nodes=True
    bg=next(n for n in w.node_tree.nodes if n.type=="BACKGROUND")
    bg.inputs[0].default_value=(.50,.59,.68,1);bg.inputs[1].default_value=.43
    c=bpy.data.cameras.new("Plate camera");cam=bpy.data.objects.new("Camera",c)
    bpy.context.collection.objects.link(cam);sc.camera=cam
    cam.location=pos;cam.rotation_euler=(Vector(at)-cam.location).to_track_quat("-Z","Y").to_euler()
    c.type="ORTHO";c.ortho_scale=scale
    unit=scale if wide else scale*.75
    light((unit*.6,-unit*.8,unit*1.3),100*(unit**2),(1,.85,.69),unit*.9,at)
    light((-unit*.7,unit*.4,unit*.8),42*(unit**2),(.58,.79,.92),unit*.5,at)
    sc.render.engine="CYCLES";sc.cycles.samples=8;sc.cycles.use_denoising=True
    sc.cycles.max_bounces=3;sc.render.film_transparent=True
    sc.render.resolution_x=840 if wide else 440;sc.render.resolution_y=430 if wide else 360
    sc.render.resolution_percentage=100
    sc.render.image_settings.file_format="PNG";sc.render.image_settings.color_mode="RGBA"
    sc.render.filepath=str(destination/(name+".png"))
    bpy.ops.render.render(write_still=True)

for i in range(1,6):
    clear();kit=append_source(f"Meowdeep_Stage{i:02d}")
    place(kit['Tile'],(0,0,0))
    place(kit['Wall'],(0,1.9,0))
    place(kit['Prop'],(-1.03,.30,0))
    table=place(kit['Table'],(.83,-.56,0),math.pi/2)
    place(kit['Lamp'],(.84,-.63,1.12))
    scene("Stage"+str(i),(5.2,-7.7,4.7),(0,.1,1.11),6.5,False)
for i,name in enumerate(("Wayfarer","Watcher")):
    clear();lib=append_source(name);rig=lib[name+"Rig"];skin=lib[name]
    for o in (rig,skin):bpy.context.collection.objects.link(o)
    rig.rotation_euler.z=.20 if i==0 else -.20
    bpy.context.scene.frame_set(9)
    scene(name,(1.3,-3.9,1.30),(0,0,.64),1.86,False)
clear()
models = artifact_models(ROOT) + [ROOT / "Game/Assets/MeowArt/Models/FinalKey.fbx"]
for index, path in enumerate(models):
    bpy.ops.import_scene.fbx(filepath=str(path), use_anim=False)
    model, = [obj for obj in bpy.context.selected_objects if obj.type == "MESH"]
    if path.stem != "FinalKey":
        apply_artifact_material(model, path)
    corners = [model.matrix_world @ Vector(p) for p in model.bound_box]
    low = Vector(tuple(min(p[a] for p in corners) for a in range(3)))
    high = Vector(tuple(max(p[a] for p in corners) for a in range(3)))
    scale = .39 / max(high - low)
    model.scale *= scale
    model.location += Vector(((index - 2.5) * .48, 0, 0)) - (low + high) * (.5 * scale)
scene("Relics",(.19,-5,1.35),(0,0,0),2.90,True)
