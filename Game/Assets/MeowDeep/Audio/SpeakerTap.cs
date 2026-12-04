using UnityEngine;

namespace MeowDeep
{
    // Sits on the active AudioListener, where OnAudioFilterRead sees the whole mix, and passes it to SpeakerRoute.
    [DisallowMultipleComponent]
    public sealed class SpeakerTap : MonoBehaviour
    {
        void OnAudioFilterRead(float[] data, int channels) => SpeakerRoute.Feed(data, channels);
    }
}
