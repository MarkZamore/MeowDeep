using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    // The artist's numbered handle has two authored poses. The host owns its selected position.
    [RequireComponent(typeof(LocationMotion))]
    public sealed class FinalLever : Mechanism
    {
        LocationMotion motion;
        bool selected;

        protected override void Awake()
        {
            motion = GetComponent<LocationMotion>();
            base.Awake();
            motion.SetOpenFraction(0f);
        }

        internal bool Selected => selected;

        internal void Toggle() => selected = !selected;
        internal void TurnOff() => selected = false;

        protected override bool Evaluate(WorldState state, float dt) => selected;

        protected override void Switched() => motion.SetOpenFraction(Active ? 1f : 0f);
    }
}
