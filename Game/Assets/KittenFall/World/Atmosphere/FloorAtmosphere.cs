using Meowdeep.LevelAssets;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep
{
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [DefaultExecutionOrder(-100)]
    public sealed class FloorAtmosphere : MonoBehaviour
    {
        public bool useLegacyFog = true;
        public bool useGroundMist = true;
        [Tooltip("Extinction per metre in the low mist layer."), Range(.025f, .22f)] public float fogDensity = .11f;
        [SerializeField, Range(.35f, 1.1f)] float mistHeight = .68f;
        [SerializeField, Tooltip("Tint of the ground mist.")] Color mistColor = Air[0];
        const float SceneLightIntensity = .19f;
        const float SceneLightRange = .58f;
        Material mist;
        GameObject volume;

        static readonly Color[] Air = {
            new Color(.36f,.45f,.48f), new Color(.42f,.40f,.47f),
            new Color(.35f,.48f,.43f), new Color(.30f,.45f,.49f),
            new Color(.43f,.40f,.40f)
        };

        void Reset() => mistColor = Air[FloorIndex(GetComponent<WorldMap>())];

        void Awake()
        {
            if (!Application.IsPlaying(gameObject)) return;

            // Apply the floor's lighting before gameplay components create temporary lights.
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                foreach (var floor in root.GetComponentsInChildren<DungeonFloor>(true))
                    floor.SetTorchIntensityScale(SceneLightIntensity);

                foreach (var light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light.type == LightType.Directional)
                    {
                        light.enabled = false;
                        continue;
                    }
                    light.intensity *= SceneLightIntensity;
                    light.range *= SceneLightRange;
                }
            }
        }

        void Start()
        {
            if (!Application.IsPlaying(gameObject)) return;
            var map = GetComponent<WorldMap>();
            int floor = FloorIndex(map);
            var palette = Air[floor];
            DynamicGI.UpdateEnvironment();
            RenderSettings.fog=useLegacyFog;
            if (useLegacyFog)
            {
                RenderSettings.fogMode=FogMode.ExponentialSquared;
                RenderSettings.fogColor=Color.Lerp(palette,Color.black,.77f);
                RenderSettings.fogDensity=.019f;
            }
            if (!useGroundMist) return;

            mist=CreateMistMaterial();
            if (!mist) return;
            var bounds=MistBounds(LevelBounds(map),NearestFloor(map));
            SetMistProperties(mist,bounds,floor);
            volume=GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name="Стелющийся туман";
            var collider=volume.GetComponent<Collider>();
            collider.enabled=false; Destroy(collider);
            volume.transform.SetParent(transform,true);
            volume.transform.position=bounds.center;
            volume.transform.localScale=bounds.size;
            var renderer=volume.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=mist;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic=false;
            RenderPipelineManager.beginCameraRendering+=RequestDepth;
        }

        static int FloorIndex(WorldMap map) => Mathf.Clamp((map ? map.floor : 1)-1,0,4);

        static Material CreateMistMaterial()
        {
            var shader=Resources.Load<Shader>("MeowAtmosphere/Mist");
            return shader ? new Material(shader){name="Приземный туман",hideFlags=HideFlags.DontSave} : null;
        }

        Bounds MistBounds(Bounds level, float ground)
        {
            var low=new Vector3(level.min.x-1,ground-.16f,level.min.z-1);
            var high=new Vector3(level.max.x+1,ground+mistHeight,level.max.z+1);
            return new Bounds((low+high)*.5f,high-low);
        }

        void SetMistProperties(Material material, Bounds bounds, int floor)
        {
            material.SetVector("_BoundsLow",bounds.min);
            material.SetVector("_BoundsHigh",bounds.max);
            material.SetFloat("_Density",fogDensity);
            material.SetFloat("_Seed",floor*14.83f);
            material.SetColor("_MistColor",mistColor);
        }

        Bounds LevelBounds(WorldMap map)
        {
            // The volume ends at the floor's actual geometry, including outer passages.
            Vector3 start=map && map.spawns.Length>0?map.spawns[0]:transform.position;
            var area=new Bounds(start,Vector3.one);
            foreach(var root in gameObject.scene.GetRootGameObjects())
                foreach(var mesh in root.GetComponentsInChildren<MeshRenderer>())
                    area.Encapsulate(mesh.bounds);
            return area;
        }
        float NearestFloor(WorldMap map)
        {
            if (!map || map.spawns.Length==0) return transform.position.y;
            Vector3 origin=map.spawns[0]+Vector3.up*.25f;
            return gameObject.scene.GetPhysicsScene().Raycast(origin,Vector3.down,out var hit,2f,~0,QueryTriggerInteraction.Ignore)
                ? hit.point.y : map.spawns[0].y;
        }

#if UNITY_EDITOR
        Material previewMist;
        Mesh previewCube;
        Bounds previewLevel;
        float previewGround;
        bool previewBoundsValid;

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering+=RenderMistPreview;
            UnityEditor.EditorApplication.hierarchyChanged+=InvalidatePreviewBounds;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering-=RenderMistPreview;
            UnityEditor.EditorApplication.hierarchyChanged-=InvalidatePreviewBounds;
            if (previewMist) DestroyImmediate(previewMist);
            previewMist=null;
            previewBoundsValid=false;
        }

        void InvalidatePreviewBounds() => previewBoundsValid=false;

        void RenderMistPreview(ScriptableRenderContext context, Camera camera)
        {
            if (Application.isPlaying || !useGroundMist || !gameObject.scene.isLoaded) return;
            var activeScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (camera.cameraType == CameraType.SceneView ? gameObject.scene != activeScene :
                camera.cameraType != CameraType.Game || camera.gameObject.scene != gameObject.scene) return;

            if (!previewCube) previewCube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (!previewMist) previewMist=CreateMistMaterial();
            if (!previewCube || !previewMist) return;

            var map=GetComponent<WorldMap>();
            if (!previewBoundsValid)
            {
                previewLevel=LevelBounds(map);
                previewGround=NearestFloor(map);
                previewBoundsValid=true;
            }
            var bounds=MistBounds(previewLevel,previewGround);
            SetMistProperties(previewMist,bounds,FloorIndex(map));
            var render=new RenderParams(previewMist)
            {
                camera=camera,
                worldBounds=bounds,
                shadowCastingMode=ShadowCastingMode.Off,
                receiveShadows=false
            };
            Graphics.RenderMesh(render,previewCube,0,Matrix4x4.TRS(bounds.center,Quaternion.identity,bounds.size));
        }
#endif

        void RequestDepth(ScriptableRenderContext context,Camera camera)
        {
            if(camera.cameraType==CameraType.Game && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) &&
                data.requiresDepthOption!=CameraOverrideOption.On)
                data.requiresDepthOption=CameraOverrideOption.On;
        }
        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering-=RequestDepth;
            if (mist) Destroy(mist);
        }
    }
}
