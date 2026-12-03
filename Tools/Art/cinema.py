"""Render four silent chapter illustrations using the original MeowDeep art library."""
import bpy
import math
import random
import sys
from pathlib import Path
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent))
from art_paths import artist_root

from geometry import Mesh,ROOT,clear,material,save_source

SRC=artist_root(ROOT)/"Meowdeep"
OUT=ROOT/"Game/Assets/MeowArt/Resources/MeowCinema"
OUT.mkdir(parents=True,exist_ok=True)

def load_set(stem):
    with bpy.data.libraries.load(str(SRC/(stem+".blend"))) as (source,target):
        target.objects=source.objects
    return {o.name.split(".")[0]:o for o in target.objects if o}

def put(ob,pos,angle=0,scale=1):
    copy=ob.copy()
    bpy.context.collection.objects.link(copy)
    copy.location=pos;copy.rotation_euler.z=angle;copy.scale=(scale,)*3
    return copy

def cat(pos,angle=0,pose="Idle",size=1,enemy=False):
    name="Watcher" if enemy else "Wayfarer"
    loaded=load_set(name)
    rig=loaded[name+"Rig"]
    skin=loaded[name]
    for o in (rig,skin):bpy.context.collection.objects.link(o)
    rig.location=pos;rig.rotation_euler.z=angle;rig.scale=(size,)*3
    for track in rig.animation_data.nla_tracks:track.mute=track.name!=pose
    bpy.context.scene.frame_set(9)
    return rig

def light(name,kind,where,energy,color,size,target):
    data=bpy.data.lights.new(name,kind)
    if kind=="AREA":data.shape="DISK";data.size=size
    else:data.shadow_soft_size=size
    data.energy=energy;data.color=color
    o=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(o)
    o.location=where
    o.rotation_euler=(Vector(target)-o.location).to_track_quat("-Z","Y").to_euler()

def camera(pos,look,lens=42):
    data=bpy.data.cameras.new("Lens");data.lens=lens
    o=bpy.data.objects.new("Lens",data);bpy.context.collection.objects.link(o)
    o.location=pos;o.rotation_euler=(Vector(look)-o.location).to_track_quat("-Z","Y").to_euler()
    bpy.context.scene.camera=o

def world(rgb,energy):
    scene=bpy.context.scene
    w=bpy.data.worlds.new("Sky");scene.world=w
    w.use_nodes=True
    shader=next(n for n in w.node_tree.nodes if n.type=="BACKGROUND")
    shader.inputs[0].default_value=(*rgb,1)
    shader.inputs[1].default_value=energy

def ring(m,center,r,thickness,mat,segments=48):
    x,y,z=center
    for i in range(segments):
        a=i*math.tau/segments;b=(i+1)*math.tau/segments
        m.rod((x+r*math.cos(a),y,z+r*math.sin(a)),(x+r*math.cos(b),y,z+r*math.sin(b)),thickness,mat,6)

def sigil(m,center,extent,mat):
    x,y,z=center
    for i in range(8):
        a=math.tau*i/8
        r=extent*(1 if i%2==0 else .69)
        nx,nz=math.cos(a),math.sin(a)
        pts=[(x+.15*r*(-nz),y,z+.15*r*nx),(x+r*nx,y,z+r*nz),
             (x+.15*r*nz,y,z-.15*r*nx),(x,y-.085*extent,z)]
        m.piece(pts,[(0,1,3),(3,1,2),(2,1,0)],mat)

def door(m):
    m.rod((0,3.12,1.62),(0,2.94,1.62),1.62,"Ink",64)
    m.rod((0,2.94,1.62),(0,2.90,1.62),1.45,"Oxide",64)
    for r,w,mat in ((1.66,.10,"Ink"),(1.57,.062,"Brass"),(1.41,.032,"Brass"),(.76,.025,"Copper"),(.42,.020,"Ember")):
        ring(m,(0,2.84,1.62),r,w,mat)
    for j in range(36):
        a=math.tau*j/36
        r=1.27 if j%3 else 1.18
        m.rod((r*math.cos(a),2.82,1.62+r*math.sin(a)),
              (1.37*math.cos(a),2.82,1.62+1.37*math.sin(a)),.012 if j%3 else .019,"Brass",6)
    for j in range(6):
        a=math.tau*j/6
        m.rod((.50*math.cos(a),2.836,1.62+.50*math.sin(a)),
              (1.16*math.cos(a+.34),2.836,1.62+1.16*math.sin(a+.34)),.019,"Ink",6)
    sigil(m,(0,2.77,1.62),.54,"Brass")
    for x in (-2.0,2.0):m.box((x,3.0,1.64),(.55,.8,3.28),"Slate",.07)
    m.box((0,3.01,3.48),(4.8,1,.42),"Mica",.08)

def room(stage,interior=True):
    kit=load_set(f"Meowdeep_Stage{stage:02d}")
    for x in range(-1,2):
        for y in range(-1,2):put(kit["Tile"],(x*4,y*4,0))
    for x in (-4,4):put(kit["Wall"],(x,3.20,0))
    for y in (-2,2):put(kit["Wall"],(-4.1,y,0),math.pi/2)
    if interior:put(kit["Wall"],(0,3.27,0))
    return kit

def wisps(mesh,seed,count,lo,hi):
    rng=random.Random(seed)
    for _ in range(count):
        p=[rng.uniform(a,b) for a,b in zip(lo,hi)]
        r=rng.uniform(.003,.012)
        mesh.oval(p,(r,r,r),"Ember",6,4)

def beacon(m,where,r=.37):
    x,y,z=where
    ring(m,(x,y,z),r,.036,"Brass",32)
    ring(m,(x,y+.012,z),r*.79,.015,"Glass",32)
    sigil(m,(x,y-.02,z),r*.83,"Ember")
    for j in range(5):
        a=j*math.tau/5
        xx=x+r*math.cos(a); zz=z+r*math.sin(a)
        m.oval((xx,y,zz),(.049,.037,.049),"Glass",10,6)

def intro_one():
    world((.15,.24,.37),.32)
    kit=room(1)
    m=Mesh();door(m)
    for x in (-2.23,2.23):
        put(kit["Lamp"],(x,2.43,.68),scale=1.3)
        light("Gate amber","POINT",(x,2.1,1.19),80,(1,.41,.14),.16,(0,0,0))
    put(kit["Prop"],(-3,1.12,0),-.19)
    cat((-1.00,.06,0),angle=2.93)
    wisps(m,81,100,(-3,-.5,.2),(3,2.7,3.0));m.obj("The first seal")
    light("Gate rim","AREA",(-2,-.2,4.5),420,(.31,.69,.73),4,(0,2,1.4))
    light("Surveyor rim","AREA",(-1.2,1.9,2.3),120,(1,.58,.25),1.4,(-1,0,.7))
    light("Soft dusk","AREA",(3.1,-2.3,2.2),160,(.53,.64,.83),3,(0,.3,.8))
    camera((2.8,-4.75,1.13),(-.05,1.70,1.42),34)

def intro_two():
    world((.26,.35,.49),.35)
    kit=room(2)
    put(kit["Wall"],(0,2.8,0))
    cat((-.39,.07,.0),angle=.24,pose="Hold")
    m=Mesh()
    m.box((.16,-.48,.48),(2.15,.8,.13),"Pine",.042)
    m.box((.19,-.52,.56),(.74,.53,.028),"Paper",.016)
    # A punched map of the descent.
    for k in range(5):
        x=-.10+.14*k;y=-.47+.074*math.sin(k*1.9)
        m.rod((x,y,.575),(x,y,.585),.026,"Oxide",8)
        if k:
            px=-.10+.14*(k-1);py=-.47+.074*math.sin((k-1)*1.9)
            m.rod((px,py,.58),(x,y,.58),.008,"Copper",5)
    put(kit["Lamp"],(.66,-.56,.545),scale=.69)
    m.obj("Survey table")
    light("Map lamp","POINT",(.64,-.55,.84),24,(1,.51,.20),.10,(0,0,0))
    light("Archive skylight","AREA",(-1.9,-1.5,2.5),160,(.43,.68,.85),2.3,(-.35,0,.8))
    light("Back contour","AREA",(-.8,1.5,1.9),180,(1,.61,.28),1.8,(-.3,0,.9))
    light("Spines","AREA",(1.6,.6,1.8),48,(1,.52,.25),2,(0,2.8,1.4))
    camera((.9,-2.42,1.43),(-.03,-.03,.86),45)

def final_one():
    world((.10,.20,.27),.30)
    kit=room(3)
    put(kit["Prop"],(-1.65,1.64,0))
    put(kit["Lamp"],(1.1,2.2,.33))
    cat((.65,.3,0),angle=-.71,pose="Hold")
    m=Mesh()
    for i in range(3):
        r=.81-i*.11
        m.rod((-.41,-.34,.11+i*.16),(-.41,-.34,.27+i*.16),r,"Ink" if i==1 else "Brass",8)
    m.rod((-.41,-.34,.58),(-.41,-.34,.60),.51,"Glass",24)
    beacon(m,(-.41,-.37,1.05),.38)
    wisps(m,411,95,(-1.2,-.45,.42),(.30,.09,1.90))
    m.obj("North star")
    light("The key","POINT",(-.41,-.26,1.17),49,(.35,.93,.85),.24,(0,0,0))
    light("Silver skylight","AREA",(2.3,-2.1,3.0),185,(.60,.77,.86),3,(0,.5,.9))
    light("Amber back rim","AREA",(.2,1.8,2.1),220,(1,.46,.17),2,(0,-.2,1.0))
    camera((.75,-3.56,1.35),(-.06,.06,.98),48)

def final_two():
    world((.72,.53,.36),.68)
    k=load_set("Meowdeep_Stage05")
    for x in (-1,0,1):
        for y in (-1,0,1):put(k["Tile"],(x*4,y*4,0))
    m=Mesh()
    for x in (-2.2,2.2):
        m.box((x,1.25,1.52),(.62,.78,3.04),"Slate",.07)
        m.box((x,1.25,.27),(.87,.93,.54),"Mica",.08)
        m.box((x,1.25,2.99),(.91,.92,.22),"Brass",.04)
    m.box((0,1.25,3.28),(5.16,.88,.48),"Mica",.06)
    for i in range(3):
        m.box((0,3+i*.80,.07+i*.10),(3.2,.82,.13+i*.20),"Chalk",.03)
    rng=random.Random(43)
    # Three continuous mountain silhouettes recede into the sky instead of repeating a single peak.
    for row,(y,mat) in enumerate(((9,"Moss"),(14,"Mica"),(19,"Chalk"))):
        ridge=[]
        for i in range(35):
            x=(i-17)*.84
            h=.83+row*.72+.48*math.sin(i*.73+row)+.50*abs(math.sin(i*.31+row)) + rng.uniform(-.23,.39)
            ridge.append((x,y+rng.uniform(-.37,.37),h))
        for a,b in zip(ridge,ridge[1:]):
            m.piece([(a[0],a[1]-.7,-.2),(b[0],b[1]-.7,-.2),b,a],[(0,1,2),(0,2,3)],mat)
    sky=Mesh()
    sky.piece([(-45,22,-8),(45,22,-8),(45,22,22),(-45,22,22)],[(0,1,2,3)],"Paper")
    skyob=sky.obj("Painted dawn")
    grad=bpy.data.materials.new("Dawn gradient")
    nt=grad.node_tree
    out=next(n for n in nt.nodes if n.type=="OUTPUT_MATERIAL")
    tex=nt.nodes.new("ShaderNodeTexCoord")
    sep=nt.nodes.new("ShaderNodeSeparateXYZ")
    ramp=nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position=.21;ramp.color_ramp.elements[0].color=(1.0,.48,.20,1)
    mid=ramp.color_ramp.elements.new(.47);mid.color=(.88,.65,.56,1)
    ramp.color_ramp.elements[-1].position=.78;ramp.color_ramp.elements[-1].color=(.30,.53,.64,1)
    emit=nt.nodes.new("ShaderNodeEmission")
    nt.links.new(tex.outputs["Generated"],sep.inputs[0]);nt.links.new(sep.outputs["Z"],ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"],emit.inputs["Color"]);nt.links.new(emit.outputs[0],out.inputs["Surface"])
    skyob.data.materials[0]=grad
    m.oval((1.65,17.6,4.12),(1.48,.18,1.48),"Ember",40,20)
    wisps(m,57,135,(-2,.6,.2),(2.4,5.3,2.7));m.obj("Morning threshold")
    cat((-.74,.35,0),angle=2.48)
    light("Morning","AREA",(2.8,4.8,4.7),1200,(1,.66,.34),4,(-.7,.6,.9))
    light("Soft horizon","AREA",(-2.6,-1.8,3.5),340,(.48,.67,.83),4,(-.6,.3,.8))
    camera((.65,-3.37,.85),(-.14,2.9,1.55),32)

def render(name,fn):
    clear()
    fn()
    scene=bpy.context.scene
    scene.render.engine="CYCLES";scene.cycles.samples=12
    scene.cycles.use_denoising=True
    scene.cycles.max_bounces=4;scene.cycles.diffuse_bounces=2
    scene.render.resolution_x=1280;scene.render.resolution_y=720;scene.render.resolution_percentage=100
    scene.render.image_settings.file_format="PNG";scene.render.image_settings.color_mode="RGB"
    scene.render.filepath=str(OUT/(name+".png"))
    save_source("Cinema_"+name)
    bpy.ops.render.render(write_still=True)
    print("Rendered",name,flush=True)

pairs=(("Intro1",intro_one),("Intro2",intro_two),("Final1",final_one),("Final2",final_two))
selected=sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
for name,fn in pairs:
    if not selected or name in selected:
        render(name,fn)
