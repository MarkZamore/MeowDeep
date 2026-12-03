using UnityEngine;

namespace MeowDeep
{
    public sealed class CatAppearance : MonoBehaviour
    {
        public Material[] coats;
        public SkinnedMeshRenderer leftArm, rightArm;

        public void SetCoat(int color, Renderer[] body, ReachArms reaches)
        {
            var coat = coats[color >= 0 && color < coats.Length ? color : 0];
            foreach (var renderer in body)
                if (System.Array.IndexOf(coats, renderer.sharedMaterial) >= 0)
                    renderer.sharedMaterial = coat;
            foreach (var renderer in reaches.Surfaces()) renderer.sharedMaterial = coat;
        }
    }
}
