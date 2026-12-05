"""Re-import the interchange files into a clean scene and audit meshes, pivots and clips."""
from pathlib import Path
import sys, json
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bpy
from art_paths import artifact_models
from geometry import ROOT,clear
report={}
floors=[ROOT/"Game/Assets/MeowdeepLocations/Models"/f"Floor{i:02d}.fbx" for i in range(1,6)]
models = ROOT / "Game/Assets/MeowArt/Models"
artifacts = artifact_models(ROOT)
carry_names = ("Key", "Lantern", "Potion", "Club")
carry = [ROOT / "Game/Assets/MeowdeepCarry/Models" / f"{name}.fbx" for name in carry_names]
for path in floors + artifacts + carry + sorted(models.glob("*.fbx")):
    clear()
    bpy.ops.import_scene.fbx(filepath=str(path),use_anim=True)
    meshes=[o for o in bpy.context.scene.objects if o.type=="MESH"]
    facts={o.name:{"dims":[round(float(d),3) for d in o.dimensions],"triangles":sum(len(p.vertices)-2 for p in o.data.polygons),"mats":len(o.material_slots)} for o in meshes}
    assert meshes,path
    if path not in floors:
        assert all(len(o.data.uv_layers) and len(o.data.materials) for o in meshes),path
    if path in artifacts:
        model, = meshes
        assert model.name == f"MD_{path.stem}_Model", path
        assert model.data.materials.keys() == [f"MD_{path.stem}"], path
    elif path in carry:
        prop, = meshes
        assert prop.name == path.stem, path
        materials = {f"{path.stem}_Body"}
        if path.stem == "Potion":
            materials.add("Potion_Glass")
        assert set(prop.data.materials.keys()) == materials, path
        assert 0 < max(prop.dimensions) < .5, path
    elif path.stem == "FinalKey":
        key, = meshes
        assert key.name == "Relic6" and key.location.length < .00001
        assert max(key.dimensions) < .40 and key.data.materials.keys() == ["Brass", "Glass", "Copper"]
    elif path.stem=="ExpeditionChest":
        assert set(facts)=={"ChestBody","ChestLid","ChestBodyLining","ChestLidLining","ChestFloorBoard"}
        assert bpy.data.objects["ChestLid"].location.z > bpy.data.objects["ChestContents"].location.z > 0
        hinge = bpy.data.objects["ChestHingeRight"].location - bpy.data.objects["ChestLid"].location
        assert hinge.x > 0 and abs(hinge.y) > .02 and abs(hinge.z) < .001
        assert all(bpy.data.objects[part].data.materials[0].name == "F01_A11_Opaque"
                   for part in ("ChestBody", "ChestLid"))
    elif path.stem == "Plank":
        assert set(facts) == {"Plank32", "Plank52", "Plank60", "Plank68"}, sorted(facts)
        for plank in meshes:
            length = int(plank.name[5:]) / 10
            width, along, height = plank.dimensions
            assert abs(along - length) < .05 and .6 < width < .7 and .12 < height < .2, (plank.name, tuple(plank.dimensions))
            assert plank.data.materials.keys() == ["PlankWood", "Ink", "Rivet"], plank.data.materials.keys()
    elif path not in floors:
        arm=next(o for o in bpy.context.scene.objects if o.type=="ARMATURE")
        actions=[a.name for a in bpy.data.actions]
        assert all(any(expected in a for a in actions) for expected in ("Idle","Walk","Run","Crouch","Hold","Joy","Sorrow")),actions
        assert len(arm.data.bones)==9 and all(v.groups for o in meshes for v in o.data.vertices)
        assert 1.22<meshes[0].dimensions.z<1.4
        facts["clips"]=actions
    else:
        assert sum(m["triangles"] for m in facts.values()) > 0,path
    report[path.stem]=facts
out=ROOT/"Build/Checks/art-models.json"
out.parent.mkdir(parents=True,exist_ok=True)
out.write_text(json.dumps(report,indent=2))
print(json.dumps(report))
