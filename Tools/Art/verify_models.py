"""Re-import the interchange files into a clean scene and audit meshes, pivots and clips."""
from pathlib import Path
import sys, json
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from geometry import ROOT,clear
report={}
for path in sorted((ROOT/"Game/Assets/Textures/Meowdeep").glob("*.fbx"))+sorted((ROOT/"Game/Assets/MeowArt/Models").glob("*.fbx")):
    clear()
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=True)
    meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    facts={o.name:{"dims":[round(float(d),3) for d in o.dimensions],"triangles":sum(len(p.vertices)-2 for p in o.data.polygons),"mats":len(o.material_slots)} for o in meshes}
    assert all(len(o.data.uv_layers) and len(o.data.materials) for o in meshes),path
    if path.stem=="Relics":
        assert set(facts)=={f"Relic{i}" for i in range(1,7)}
        assert all(max(o.dimensions)<.40 and o.location.length<.00001 for o in meshes)
    elif path.parent.name=="Models":
        arm=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
        actions=[a.name for a in bpy.data.actions]
        assert all(any(expected in a for a in actions) for expected in ("Idle","Walk","Run","Crouch","Hold","Joy","Sorrow")),actions
        assert len(arm.data.bones)==9 and all(v.groups for o in meshes for v in o.data.vertices)
        assert 1.22<meshes[0].dimensions.z<1.4
        facts["clips"]=actions
    else:
        assert set(facts)=={"Tile","Wall","Ceiling","Prop","Lamp","Table"},facts.keys()
        assert facts["Tile"]["dims"][:2]==[4,4]
        assert facts["Wall"]["dims"][0]==4 and facts["Wall"]["dims"][2]==3
        assert all(o.location.length<.00001 for o in meshes)
    report[path.stem]=facts
out=ROOT/"Build/Checks/art-models.json"
out.parent.mkdir(parents=True,exist_ok=True)
out.write_text(json.dumps(report,indent=2))
print(json.dumps(report))
