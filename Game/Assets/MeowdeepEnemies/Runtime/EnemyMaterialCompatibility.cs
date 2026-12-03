using UnityEngine;

namespace Meowdeep.EnemyAssets
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class EnemyMaterialCompatibility : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        [SerializeField] private SkinnedMeshRenderer target;

        private void OnEnable()
        {
            if (!target || !target.sharedMaterial || target.HasPropertyBlock())
                return;

            // This renderer uses the standard URP draw path for its textured skin.
            var properties = new MaterialPropertyBlock();
            properties.SetColor(BaseColor, target.sharedMaterial.GetColor(BaseColor));
            target.SetPropertyBlock(properties);
        }
    }
}