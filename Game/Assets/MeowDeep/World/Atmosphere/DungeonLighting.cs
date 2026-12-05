using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class DungeonLighting : MonoBehaviour
    {
        const float SceneLightIntensity = .19f;
        const float SceneLightRange = .58f;

        void Awake()
        {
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

        void Start() => DynamicGI.UpdateEnvironment();
    }
}
