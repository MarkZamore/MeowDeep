using System;
using UnityEngine;

namespace MeowDeep
{
    public sealed class CatAppearance : MonoBehaviour
    {
        public Material[] coats;
        public SkinnedMeshRenderer leftArm, rightArm;

        MaterialPropertyBlock properties;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        internal void SetCoat(int color, Renderer[] body, ReachArms reaches)
        {
            var coat = coats[color >= 0 && color < coats.Length ? color : 0];
            foreach (var renderer in body)
                if (Array.IndexOf(coats, renderer.sharedMaterial) >= 0) Apply(renderer, coat);
            foreach (var renderer in reaches.Surfaces()) Apply(renderer, coat);
        }

        void Apply(Renderer renderer, Material coat)
        {
            renderer.sharedMaterial = coat;
            properties ??= new MaterialPropertyBlock();
            // Bind the atlas per renderer so simultaneously visible cats retain their own coat.
            renderer.GetPropertyBlock(properties);
            properties.SetTexture(BaseMap, coat.GetTexture(BaseMap));
            renderer.SetPropertyBlock(properties);
        }
    }
}
