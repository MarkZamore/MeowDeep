using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    internal static class FloorCutscenePause
    {
        static readonly List<(Animator animator, float speed)> animations = new();
        static SimulationMode originalMode;
        static int pausedScene;

        internal static void Sync(WorldState state, Scene active)
        {
            bool playing = active.IsValid() && state?.scene == active.name && !state.transitioning &&
                           FloorCutscene.Playing(state);
            if (pausedScene != 0 && (!playing || active.handle != pausedScene)) Resume();
            if (!playing || pausedScene != 0) return;

            pausedScene = active.handle;
            originalMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            foreach (var root in active.GetRootGameObjects())
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (!animator.isActiveAndEnabled) continue;
                animations.Add((animator, animator.speed));
                animator.speed = 0f;
            }
        }

        internal static void Resume()
        {
            if (pausedScene == 0) return;
            Physics.simulationMode = originalMode;
            foreach (var (animator, speed) in animations)
                if (animator) animator.speed = speed;
            animations.Clear();
            pausedScene = 0;
        }
    }
}
