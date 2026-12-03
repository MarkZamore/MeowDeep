using UnityEngine;
using UnityEngine.AI;

namespace Meowdeep.LevelAssets
{
    // The game owns permissions, keys, animation timing, and network authority.
    [DisallowMultipleComponent]
    public sealed class LocationMotion : MonoBehaviour
    {
        public Vector3 closedLocalPosition, openLocalPosition;
        public Quaternion closedLocalRotation = Quaternion.identity, openLocalRotation = Quaternion.identity;

        public NavMeshObstacle shaftBlocker;

        public void SetOpenFraction(float fraction)
        {
            float t = Mathf.Clamp01(fraction);
            if (shaftBlocker) shaftBlocker.enabled = t > .025f;
            transform.SetLocalPositionAndRotation(Vector3.Lerp(closedLocalPosition, openLocalPosition, t),
                Quaternion.Slerp(closedLocalRotation, openLocalRotation, t));
        }
    }
}

