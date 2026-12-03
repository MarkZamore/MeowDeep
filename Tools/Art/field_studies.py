"""Render orthographic studies of the shipped kits for the design atlas."""
import math
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from mathutils import Vector
from art_paths import artist_root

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
clear();pieces=append_source("Relics")
for i in range(6):
    place(pieces["Relic"+str(i+1)],((i-2.5)*.45,0,0),.25)
scene("Relics",(.19,-5,1.35),(0,0,0),2.90,True)
