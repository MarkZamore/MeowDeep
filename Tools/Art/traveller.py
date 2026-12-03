"""Sculpt two original segmented, skinned survey cats and author locomotion loops."""
import math
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from mathutils import Vector
from geometry import Mesh, ROOT, clear, export, save_source

def ear(mesh, side, dark, fur):
    x=side*.205
    # A rounded wedge with a contrasting inset and a nick at one tip.
    outline=[(x-side*.13,.955),(x+side*.13,1.015),(x+side*.114,1.29),(x+side*.06,1.265)]
    pts=[(a,y,z) for y in (-.115,.065) for a,z in outline]
    mesh.piece(pts,[(0,1,2,3),(7,6,5,4),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],fur)
    inner=[(x-side*.064,-.119,1.001),(x+side*.093,-.119,1.061),(x+side*.08,-.119,1.226)]
    mesh.piece(inner,[(0,1,2),(2,1,0)],"Burgundy" if dark else "Rose")

def cat(dark):
    clear()
    name="Watcher" if dark else "Wayfarer"
    fur="Night" if dark else "Fur"
    stripe="Ghost" if dark else "Tabby"
    muzzle="Ghost" if dark else "Cream"
    coat="Burgundy" if dark else "Coat"
    scarf="Violet" if dark else "Scarf"
    bones={
      "hips":((0,0,.30),(0,0,.49),None),"chest":((0,0,.49),(0,0,.71),"hips"),
      "head":((0,0,.71),(0,0,.99),"chest"),
      "tail":((0,.14,.36),(0,.40,.38),"hips"),
      "tailTip":((0,.4,.38),(.08,.52,.64),"tail")
    }
    for suffix,s in (("L",1),("R",-1)):
        bones["arm."+suffix]=((s*.18,0,.65),(s*.22,-.018,.44),"chest")
        bones["leg."+suffix]=((s*.12,0,.36),(s*.14,0,.10),"hips")
    arm=bpy.data.armatures.new("TravelBones")
    rig=bpy.data.objects.new(name+"Rig",arm)
    bpy.context.collection.objects.link(rig)
    bpy.context.view_layer.objects.active=rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for bone,(head,tail,parent) in bones.items():
        b=arm.edit_bones.new(bone)
        b.head=head;b.tail=tail
        if parent:b.parent=arm.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    layers={key:Mesh() for key in bones}
    pelvis,body,head,tail,tip=[layers[k] for k in ("hips","chest","head","tail","tailTip")]
    pelvis.oval((0,.02,.36),(.182,.151,.14),"Leather")
    body.oval((0,0,.51),(.208,.158,.246),coat,20,12)
    body.oval((0,-.012,.405),(.21,.16,.055),"Leather")
    body.box((0,-.168,.414),(.075,.024,.056),"Brass",.008)
    body.box((0,-.183,.414),(.045,.01,.032),"Ink")
    body.oval((0,0,.707),(.195,.148,.065),scarf,18,6)
    body.piece([(-.16,-.095,.73),(.11,-.139,.72),(-.058,-.189,.50)],[(0,1,2),(2,1,0)],scarf)
    # Canvas instrument roll is visibly distinct from the silhouette of the arms.
    body.box((0,.158,.545),(.294,.13,.27),"Leather",.039)
    body.box((0,.23,.614),(.302,.029,.10),coat,.018)
    for s in (-1,1):
        body.rod((s*.104,.236,.433),(s*.104,.236,.655),.016,"Brass",6)
    body.rod((.058,-.166,.585),(.132,-.173,.44),.013,"Brass",7)
    body.rod((.12,-.15,.475),(.12,-.187,.475),.053,"Brass",12)
    body.rod((.12,-.187,.475),(.12,-.192,.475),.038,"Glass" if not dark else "RedEye",12)
    body.rod((.105,-.196,.457),(.134,-.196,.493),.004,"Ink",5)

    head.oval((0,-.016,.896),(.301,.232,.255),fur,24,15)
    for s in (-1,1):
        ear(head,s,dark,fur)
        head.oval((s*.16,-.199,.924),(.1,.056,.106),"Ink",20,10)
        head.oval((s*.154,-.237,.921),(.079,.036,.087),"RedEye" if dark else "Brass",20,10)
        head.oval((s*.149,-.264,.922),(.035,.012,.066),"Ink",14,9)
        head.oval((s*.148-.017,-.274,.958),(.017,.007,.020),"Paper",10,7)
        head.oval((s*.074,-.218,.832),(.086,.053,.058),muzzle,16,9)
        for j in range(3):
            y=-.22+j*.012; z=.827-j*.017
            head.rod((s*.123,y,z),(s*(.29+.017*j),y-.010,z+.019-j*.009),.0048,stripe,5,end=.001)
        head.oval((s*.23,-.125,.822),(.054,.043,.024),stripe,10,6)
    for x,height in ((-.08,.075),(0,.1),(.08,.075)):
        head.oval((x,-.16,1.055),(.018,.018,height*.52),stripe,10,7)
    head.piece([(-.046,-.268,.863),(.046,-.268,.863),(0,-.282,.825),(0,-.29,.854)],
               [(0,1,3),(1,2,3),(2,0,3),(2,1,0)],"Rose" if not dark else "Ink")
    head.rod((0,-.269,.825),(0,-.268,.812),.006,"Ink",6)
    for s in (-1,1):
        head.rod((0,-.268,.812),(s*.032,-.261,.802),.005,"Ink",6,end=.002)
    # One clipped brass ear ring identifies the wayfarer at menu distance.
    for i in range(12):
        a=i*math.tau/12; b=(i+1)*math.tau/12
        head.rod((-.31+.039*math.cos(a),-.028,1.087+.050*math.sin(a)),
                 (-.31+.039*math.cos(b),-.028,1.087+.050*math.sin(b)),.007,"Brass",5)
    for suffix,s in (("L",1),("R",-1)):
        arm_mesh=layers["arm."+suffix]
        arm_mesh.oval((s*.218,.0,.563),(.078,.092,.134),coat,16,9)
        arm_mesh.oval((s*.235,-.013,.465),(.064,.08,.047),scarf,16,8)
        arm_mesh.oval((s*.239,-.024,.423),(.067,.078,.078),fur,16,9)
        leg=layers["leg."+suffix]
        leg.oval((s*.116,.0,.25),(.087,.092,.139),coat,16,10)
        leg.oval((s*.122,-.012,.133),(.09,.10,.092),"Leather",16,9)
        leg.oval((s*.123,-.044,.077),(.1,.137,.075),stripe,16,9)
        leg.box((s*.123,-.047,.024),(.168,.203,.04),"Leather",.019)
    tail.rod((0,.12,.37),(0,.396,.389),.064,fur,12,end=.059)
    tip.oval((0,.394,.396),(.060,.061,.060),fur,12,8)
    tip.rod((0,.393,.394),(.07,.49,.574),.06,fur,12,end=.066)
    tip.rod((.046,.462,.516),(.066,.491,.563),.068,stripe,12)
    tip.rod((.07,.49,.574),(.105,.502,.687),.065,stripe,12,end=.049)
    tip.oval((.105,.502,.685),(.049,.048,.051),stripe,12,8)
    parts=[]
    for key,mesh in layers.items():
        piece=mesh.obj(key+" mesh")
        group=piece.vertex_groups.new(name=key)
        group.add(list(range(len(piece.data.vertices))),1,"REPLACE")
        parts.append(piece)
    bpy.ops.object.select_all(action="DESELECT")
    for ob in parts:ob.select_set(True)
    bpy.context.view_layer.objects.active=parts[0]
    bpy.ops.object.join()
    skin=bpy.context.object;skin.name=name;skin.data.name=name+"Skin"
    skin.parent=rig
    mod=skin.modifiers.new("Travel bones","ARMATURE");mod.object=rig
    anim=rig.animation_data_create()
    scene=bpy.context.scene;scene.render.fps=30
    for label,duration in (("Idle",72),("Walk",32),("Run",20),("Crouch",44),("Hold",54),("Joy",36),("Sorrow",48)):
        action=bpy.data.actions.new(label)
        anim.action=action
        for k in range(9):
            f=round(k*duration/8)+1
            a=k*math.tau/8;wave=math.sin(a);bob=.5-.5*math.cos(a*2)
            for pb in rig.pose.bones:
                pb.rotation_mode="XYZ";pb.rotation_euler=(0,0,0);pb.location=(0,0,0)
            hips=rig.pose.bones["hips"];chest=rig.pose.bones["chest"];face=rig.pose.bones["head"]
            hips.location.y=.007*(1-math.cos(a))
            face.rotation_euler.z=.045*wave
            chest.rotation_euler.x=.018*wave
            rig.pose.bones["tail"].rotation_euler.z=.10*wave
            rig.pose.bones["tailTip"].rotation_euler.x=.11*math.cos(a)
            if label in ("Walk","Run"):
                amp=.51 if label=="Walk" else .91
                hips.location.y=(.022 if label=="Walk" else .052)*bob
                chest.rotation_euler.x=-.10 if label=="Run" else -.03
                for suffix,s in (("L",1),("R",-1)):
                    rig.pose.bones["leg."+suffix].rotation_euler.x=amp*s*wave
                    rig.pose.bones["arm."+suffix].rotation_euler.x=-amp*.8*s*wave
            if label=="Crouch":
                hips.location.y=-.17+.008*bob
                chest.rotation_euler.x=.28
                face.rotation_euler.x=-.13
                for suffix in ("L","R"):
                    rig.pose.bones["leg."+suffix].rotation_euler.x=-.83
            if label=="Hold":
                for suffix,s in (("L",1),("R",-1)):
                    arm=rig.pose.bones["arm."+suffix]
                    arm.rotation_euler.x=-1.22+.03*wave
                    arm.rotation_euler.z=s*.23
            if label=="Joy":
                hips.location.y=.065*bob
                face.rotation_euler.z=.12*wave
                for suffix,s in (("L",1),("R",-1)):
                    rig.pose.bones["arm."+suffix].rotation_euler.z=s*(.22+.90*bob)
            if label=="Sorrow":
                face.rotation_euler.x=.30+.08*bob
                chest.rotation_euler.x=.17
                rig.pose.bones["tailTip"].rotation_euler.x=-.52
            for pb in rig.pose.bones:
                pb.keyframe_insert("location",frame=f,group=pb.name)
                pb.keyframe_insert("rotation_euler",frame=f,group=pb.name)
        slot=anim.action_slot
        track=anim.nla_tracks.new();track.name=label
        strip=track.strips.new(label,1,action)
        if slot:strip.action_slot=slot
        anim.action=None
    scene.frame_set(1)
    # Wayfarer is a Blender source for the ending illustrations and field atlas.
    if dark:
        export(ROOT/"Game/Assets/MeowArt/Models"/(name+".fbx"),[rig,skin],True)
    for track in anim.nla_tracks:track.mute=track.name!="Idle"
    scene.frame_set(1);save_source(name)
    print(name,len(skin.data.vertices),"vertices",len(rig.data.bones),"bones")

cat(False)
cat(True)
