using System;
using UnityEngine;

namespace MeowDeep
{
    public sealed class CatAppearance : MonoBehaviour
    {
        public Material[] coats;
        [Tooltip("Цвет шерсти рук для каждого окраса, по порядку coats. Его получает второй подмеш сетки руки.")]
        public Color[] furs;
        public SkinnedMeshRenderer leftArm, rightArm;

        MaterialPropertyBlock properties;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        internal void SetCoat(int color, Renderer[] body, ReachArms reaches)
        {
            int index = color >= 0 && color < coats.Length ? color : 0;
            var coat = coats[index];
            var fur = furs != null && index < furs.Length ? furs[index] : Color.white;
            foreach (var renderer in body)
                if (Array.IndexOf(coats, renderer.sharedMaterial) >= 0) Apply(renderer, coat, fur);
            if (reaches)
                foreach (var renderer in reaches.Surfaces()) Apply(renderer, coat, fur);
        }

        void Apply(Renderer renderer, Material coat, Color fur)
        {
            properties ??= new MaterialPropertyBlock();
            int slots = renderer.sharedMaterials.Length;
            if (slots < 2)
            {
                renderer.sharedMaterial = coat;
                // Bind the atlas per renderer so simultaneously visible cats retain their own coat.
                renderer.GetPropertyBlock(properties);
                properties.SetTexture(BaseMap, coat.GetTexture(BaseMap));
                renderer.SetPropertyBlock(properties);
                return;
            }
            // An arm: the artist atlases paint its sleeve and paw alike in every coat, so only the toe pads keep
            // the atlas. The second submesh, the rest of the arm, takes the plain fur colour of the coat.
            var materials = new Material[slots];
            for (int i = 0; i < slots; i++) materials[i] = coat;
            renderer.sharedMaterials = materials;
            properties.Clear();
            properties.SetTexture(BaseMap, coat.GetTexture(BaseMap));
            renderer.SetPropertyBlock(properties, 0);
            properties.Clear();
            properties.SetTexture(BaseMap, Texture2D.whiteTexture);
            properties.SetColor(BaseColor, fur);
            renderer.SetPropertyBlock(properties, 1);
        }
    }
}
