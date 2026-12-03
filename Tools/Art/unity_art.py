"""Connect the exported surfaces to URP and configure the two character importers."""
from pathlib import Path
import json
import re
import uuid

ROOT=Path(__file__).resolve().parents[2]
ASSETS=ROOT/"Game/Assets"
PALETTE=json.loads(Path(__file__).with_name("palette.json").read_text())
def asset_id(path):
    meta=Path(str(path)+".meta")
    if meta.exists():
        m=re.search(r"^guid: ([0-9a-f]+)",meta.read_text(),re.M)
        if m: return m[1]
    return uuid.uuid5(uuid.NAMESPACE_URL,"meowdeep.art/"+path.relative_to(ASSETS).as_posix()).hex

def write(path,body):
    path.parent.mkdir(parents=True,exist_ok=True)
    if not path.exists() or path.read_text()!=body:
        path.write_text(body,encoding="utf8")

def meta(path,importer):
    body=f"fileFormatVersion: 2\nguid: {asset_id(path)}\n"+importer+"\n"
    write(Path(str(path)+".meta"),body)

def color_hex(code):
    rgb=[int(code[i:i+2],16)/255 for i in (1,3,5)]
    return "{r: %.5f, g: %.5f, b: %.5f, a: 1}"%tuple(rgb)

def surface(name,code,kind):
    texture=ASSETS/"MeowArt/Surfaces"/(name+".png")
    mat=ASSETS/"MeowArt/Materials"/(name+".mat")
    meta(texture,"TextureImporter:\n  serializedVersion: 13\n  mipmaps:\n    mipMapMode: 0\n    enableMipMap: 1\n    sRGBTexture: 1\n  textureType: 0\n  textureShape: 1\n  maxTextureSize: 256")
    ref="{fileID: 2800000, guid: "+asset_id(texture)+", type: 3}"
    emission=color_hex(code) if kind=="glow" else "{r: 0, g: 0, b: 0, a: 1}"
    keys="\n  - _EMISSION" if kind=="glow" else " []"
    body=f"""%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!21 &2100000
Material:
  serializedVersion: 8
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_Name: {name}
  m_Shader: {{fileID: 4800000, guid: 933532a4fcc9baf4fa0491de14d08ed7, type: 3}}
  m_Parent: {{fileID: 0}}
  m_ModifiedSerializedProperties: 0
  m_ValidKeywords:{keys}
  m_InvalidKeywords: []
  m_LightmapFlags: {2 if kind=='glow' else 4}
  m_EnableInstancingVariants: 1
  m_DoubleSidedGI: 0
  m_CustomRenderQueue: -1
  stringTagMap: {{}}
  disabledShaderPasses: []
  m_LockedProperties:
  m_SavedProperties:
    serializedVersion: 3
    m_TexEnvs:
    - _BaseMap:
        m_Texture: {ref}
        m_Scale: {{x: 1, y: 1}}
        m_Offset: {{x: 0, y: 0}}
    m_Ints: []
    m_Floats:
    - _Metallic: {.45 if kind=='metal' else .02}
    - _Smoothness: {.53 if kind=='metal' else .25}
    - _Cull: 2
    - _ZWrite: 1
    - _SrcBlend: 1
    - _DstBlend: 0
    m_Colors:
    - _BaseColor: {{r: 1, g: 1, b: 1, a: 1}}
    - _EmissionColor: {emission}
  m_BuildTextureStacks: []
"""
    write(mat,body)
    meta(mat,"NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 2100000\n  userData: \n  assetBundleName: \n  assetBundleVariant: ")
    return asset_id(mat)

mapping={k:surface(k,*v) for k,v in PALETTE.items()}
paths=[ASSETS/"Textures/Meowdeep"/f"Meowdeep_Stage{i:02d}.fbx" for i in range(1,6)]
paths += [ASSETS/"MeowArt/Models"/f"{name}.fbx" for name in ("Wayfarer","Watcher","Relics")]
for path in paths:
    entries="".join(f"  - first:\n      type: UnityEngine:Material\n      assembly: UnityEngine.CoreModule\n      name: {name}\n    second: {{fileID: 2100000, guid: {guid}, type: 2}}\n" for name,guid in mapping.items())
    rigged=path.stem in ("Wayfarer","Watcher")
    cfg=f"""ModelImporter:
  serializedVersion: 24300
  internalIDToNameTable: []
  externalObjects:
{entries.rstrip()}
  materials:
    materialImportMode: 2
    materialName: 0
    materialSearch: 1
    materialLocation: 1
  animations:
    legacyGenerateAnimations: 4
    bakeSimulation: 0
    resampleCurves: 1
    optimizeGameObjects: 0
    animationCompression: 0
    clipAnimations: []
    isReadable: 0
  meshes:
    globalScale: 1
    meshCompression: 0
    addColliders: 0
    useSRGBMaterialColor: 1
    preserveHierarchy: 1
    useFileUnits: 1
    useFileScale: 1
    weldVertices: 1
    importVisibility: 0
    importBlendShapes: 0
    importCameras: 0
    importLights: 0
  tangentSpace:
    normalSmoothAngle: 60
    normalImportMode: 0
    tangentImportMode: 3
  importAnimation: {1 if rigged else 0}
  animationType: {2 if rigged else 0}
  avatarSetup: {1 if rigged else 0}
  userData: """
    meta(path,cfg)
for name in ("Intro1","Intro2","Final1","Final2","MeowDeepIcon","Cursor"):
    path=(ASSETS/"MeowArt"/("Resources/MeowCinema" if name.startswith(("Intro","Final")) else "Interface")/(name+".png"))
    cfg=f"""TextureImporter:
  serializedVersion: 13
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: {1 if name=='Cursor' else 0}
  maxTextureSize: 2048
  textureType: {7 if name=='Cursor' else 0}
  textureShape: 1
  alphaIsTransparency: {1 if name in ('MeowDeepIcon','Cursor') else 0}
  nPOTScale: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    wrapU: 1
    wrapV: 1
    wrapW: 1"""
    meta(path,cfg)
