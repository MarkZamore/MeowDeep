using UnityEngine;

namespace MeowDeep.PuzzleRooms
{
    public sealed class BridgeIndicator : MonoBehaviour
    {
        [SerializeField] Mechanism state;
        [SerializeField] Renderer lens;
        [SerializeField] int slot;
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int EmissionMap = Shader.PropertyToID("_EmissionMap");
        static readonly Color On = new Color(.38f, .8f, .24f, 1f);
        MaterialPropertyBlock block;
        Color originalColor;
        Texture originalMap;
        bool initialized, shown;

        void Start()
        {
            block = new MaterialPropertyBlock();
            var material = lens.sharedMaterials[slot];
            originalColor = material.GetColor(EmissionColor);
            originalMap = material.GetTexture(EmissionMap);
        }

        void LateUpdate()
        {
            if (initialized && shown == state.Active) return;
            initialized = true;
            shown = state.Active;
            lens.GetPropertyBlock(block, slot);
            block.SetColor(EmissionColor, shown ? On : originalColor * .08f);
            block.SetTexture(EmissionMap, shown || !originalMap ? Texture2D.whiteTexture : originalMap);
            lens.SetPropertyBlock(block, slot);
        }
    }
}
