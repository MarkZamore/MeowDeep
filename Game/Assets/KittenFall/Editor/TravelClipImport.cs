#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace MeowDeep.EditorTools
{
    internal sealed class TravelClipImport : AssetPostprocessor
    {
        const string Cast = "Assets/MeowArt/Models/";

        void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (assetPath != Cast + "Wayfarer.fbx" && assetPath != Cast + "Watcher.fbx") return;
            string take = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            bool loop = take == "Idle" || take == "Walk" || take == "Run" || take == "Crouch" || take == "Hold";
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (settings.loopTime == loop) return;
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }
    }
}
#endif
