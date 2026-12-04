using UnityEngine;

namespace MeowDeep
{
    // Optional binding on the visual prefab for a Generic rig with a different skeleton.
    [DisallowMultipleComponent]
    public sealed class ActorRagdollRig : MonoBehaviour
    {
        [System.Serializable]
        public struct Limbs
        {
            public Transform upperArm, forearm, hand, thigh, shin, foot;
        }

        public Transform hips, chest, head;
        public Limbs left, right;
        [Tooltip("Torso forward in chest-local coordinates. Leave at zero to use the character's forward in the reference pose.")]
        public Vector3 chestForward;
    }
}
