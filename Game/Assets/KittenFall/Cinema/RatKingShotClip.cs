
using UnityEngine;
using UnityEngine.Playables;

namespace MeowDeep
{
    public sealed class RatKingShotClip : PlayableAsset
    {
        public ExposedReference<RatKingShot> shot;
        public override double duration => RatKingShot.Duration;

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            var playable = ScriptPlayable<ShotBehaviour>.Create(graph);
            playable.GetBehaviour().shot = shot.Resolve(graph.GetResolver());
            return playable;
        }

        sealed class ShotBehaviour : PlayableBehaviour
        {
            internal RatKingShot shot;
            public override void PrepareFrame(Playable playable, FrameData info)
            {
                if (shot) shot.Sample((float)playable.GetTime());
            }
        }
    }
}
