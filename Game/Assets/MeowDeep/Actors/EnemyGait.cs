using UnityEngine;

namespace MeowDeep
{
    // Distances for one complete left/right cycle in the scaled encounter rigs, in metres.
    internal readonly struct EnemyGait
    {
        internal static readonly int Phase = Animator.StringToHash("GaitPhase");
        readonly float walkCycle, runCycle;

        EnemyGait(float walkCycle, float runCycle)
        {
            this.walkCycle = walkCycle;
            this.runCycle = runCycle;
        }

        internal static EnemyGait For(EnemyKind kind) => kind switch
        {
            EnemyKind.Blind => new EnemyGait(.98f, 1.72f),
            EnemyKind.Golem => new EnemyGait(1.04f, 1.80f),
            EnemyKind.Mimic => new EnemyGait(.92f, 1.68f),
            EnemyKind.RatKing => new EnemyGait(1.22f, 1.86f),
            _ => new EnemyGait(1.10f, 1.85f)
        };

        internal static readonly EnemyGait Scout = new EnemyGait(.70f, 1.25f);

        internal float Advance(float phase, float distance, bool running) =>
            Mathf.Repeat(phase + distance / (running ? runCycle : walkCycle), 1f);
    }
}
