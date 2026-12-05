using UnityEngine;

namespace MeowDeep
{
    internal static class EnemyAppearance
    {
        // Uniform factors fit the authored standing poses to the encounter capsule.
        internal static Animator Create(EnemyKind kind, Transform parent) => kind switch
        {
            EnemyKind.Blind => Spawn("blind_rat", parent, 2.21f),
            EnemyKind.Mimic => Spawn("mimic", parent, 2.20f),
            EnemyKind.Golem => Spawn("warden", parent, 2.22f),
            EnemyKind.RatKing => Spawn("king_rat", parent, 2.32f),
            _ => Spawn("stupid_rat", parent, 3.19f)
        };

        internal static Animator CreateFollower(Transform parent) => Spawn("small_rat", parent, .85f);

        static Animator Spawn(string model, Transform parent, float scale)
        {
            var prefab = Resources.Load<GameObject>("EnemyArt/Enemy_" + model);
            var visual = Object.Instantiate(prefab, parent, false);
            visual.transform.localScale *= scale;
            var animator = visual.GetComponent<Animator>();
            animator.applyRootMotion = false;
            Soundscape.AdoptWorldSources(visual);
            return animator;
        }
    }
}
