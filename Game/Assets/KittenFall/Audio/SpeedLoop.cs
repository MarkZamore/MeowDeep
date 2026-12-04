using UnityEngine;

namespace MeowDeep
{
    // A looped world sound that follows how fast something moves: the hinge of a turning door, a prop dragged by a paw.
    // Silent below `quiet`, full at `loud`; the faster the motion, the louder and higher the loop.
    internal sealed class SpeedLoop
    {
        readonly string clip;
        readonly float quiet, loud, gain, lowPitch, highPitch;
        AudioSource source;
        float speed;

        public SpeedLoop(string clip, float quiet, float loud, float gain, float lowPitch, float highPitch)
        {
            this.clip = clip;
            this.quiet = quiet;
            this.loud = loud;
            this.gain = gain;
            this.lowPitch = lowPitch;
            this.highPitch = highPitch;
        }

        // `rate` is the speed seen this frame. The host moves bodies in physics steps, so a single frame may show no
        // motion at all: the speed rises quickly and falls over a few frames instead.
        public void Drive(float rate, Transform parent, Vector3 position, float dt)
        {
            if (dt <= 0f) return;
            speed = Mathf.Lerp(speed, rate, 1f - Mathf.Exp(-(rate > speed ? 14f : 6f) * dt));
            float level = Mathf.InverseLerp(quiet, loud, speed);
            if (level <= 0f)
            {
                if (source && source.isPlaying) source.Stop();
                return;
            }
            if (!source) source = Soundscape.AttachLoop(clip, parent, position);
            if (!source) return;
            if (!source.isPlaying)
            {
                source.time = Random.Range(0f, source.clip.length * .9f);
                source.Play();
            }
            source.volume = gain * Mathf.Sqrt(level);
            source.pitch = Mathf.Lerp(lowPitch, highPitch, level);
        }
    }
}
