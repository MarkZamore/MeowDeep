using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MeowDeep
{
    [DisallowMultipleComponent]
    public sealed class FloorAtmosphere : MonoBehaviour
    {
        public bool useLegacyFog = true;
        public bool useGroundMist = true;
        [Tooltip("Extinction per metre in the low mist layer."), Range(.025f, .22f)] public float fogDensity = .11f;
        [SerializeField, Range(.35f, 1.1f)] float mistHeight = .68f;
        Material night, mist;
        GameObject volume;
        Material previousSky;

        static readonly Color[] Air = {
            new Color(.36f,.45f,.48f), new Color(.42f,.40f,.47f),
            new Color(.35f,.48f,.43f), new Color(.30f,.45f,.49f),
            new Color(.43f,.40f,.40f)
        };

        void Start()
        {
            int floor = Mathf.Clamp((WorldMap.Current ? WorldMap.Current.floor : 1)-1,0,4);
            var palette = Air[floor];
            previousSky = RenderSettings.skybox;
            var skyShader = Resources.Load<Shader>("MeowAtmosphere/Night");
            if (skyShader)
            {
                night=new Material(skyShader){name="Небо над шахтой",hideFlags=HideFlags.DontSave};
                night.SetColor("_Horizon",Color.Lerp(palette,new Color(.13f,.16f,.22f),.54f));
                RenderSettings.skybox=night;
            }
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.35f,.39f,.45f);
            RenderSettings.ambientEquatorColor=new Color(.24f,.26f,.27f);
            RenderSettings.ambientGroundColor=new Color(.12f,.13f,.15f);
            RenderSettings.fog=useLegacyFog;
            if (useLegacyFog)
            {
                RenderSettings.fogMode=FogMode.ExponentialSquared;
                RenderSettings.fogColor=Color.Lerp(palette,Color.black,.77f);
                RenderSettings.fogDensity=.019f;
            }
            if (!useGroundMist) return;

            var shader=Resources.Load<Shader>("MeowAtmosphere/Mist");
            if (!shader) return;
            mist=new Material(shader){name="Приземный туман",hideFlags=HideFlags.DontSave};
            var bounds=LevelBounds();
            float ground=NearestFloor();
            float minY=ground-.16f, maxY=ground+mistHeight;
            Vector3 low=new Vector3(bounds.min.x-1,minY,bounds.min.z-1);
            Vector3 high=new Vector3(bounds.max.x+1,maxY,bounds.max.z+1);
            mist.SetVector("_BoundsLow",low); mist.SetVector("_BoundsHigh",high);
            mist.SetFloat("_Density",fogDensity);
            mist.SetFloat("_Seed",floor*14.83f);
            mist.SetColor("_MistColor",palette);
            volume=GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name="Стелющийся туман";
            var collider=volume.GetComponent<Collider>();
            collider.enabled=false; Destroy(collider);
            volume.transform.SetParent(transform,true);
            volume.transform.position=(low+high)*.5f;
            volume.transform.localScale=high-low;
            var renderer=volume.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=mist;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic=false;
            RenderPipelineManager.beginCameraRendering+=RequestDepth;
        }

        Bounds LevelBounds()
        {
            // The volume ends at the floor's actual geometry, including outer passages.
            var map=WorldMap.Current;
            Vector3 start=map && map.spawns.Length>0?map.spawns[0]:transform.position;
            var area=new Bounds(start,Vector3.one);
            foreach(var root in gameObject.scene.GetRootGameObjects())
                foreach(var mesh in root.GetComponentsInChildren<MeshRenderer>())
                    area.Encapsulate(mesh.bounds);
            return area;
        }
        float NearestFloor()
        {
            var map=WorldMap.Current;
            if (!map || map.spawns.Length==0) return transform.position.y;
            Vector3 origin=map.spawns[0]+Vector3.up*.25f;
            return Physics.Raycast(origin,Vector3.down,out var hit,2f,~0,QueryTriggerInteraction.Ignore)
                ? hit.point.y : map.spawns[0].y;
        }
        void RequestDepth(ScriptableRenderContext context,Camera camera)
        {
            if(camera.cameraType==CameraType.Game && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data) &&
                data.requiresDepthOption!=CameraOverrideOption.On)
                data.requiresDepthOption=CameraOverrideOption.On;
        }
        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering-=RequestDepth;
            if (night && RenderSettings.skybox==night) RenderSettings.skybox=previousSky;
            if (night) Destroy(night);
            if (mist) Destroy(mist);
        }
    }
}
