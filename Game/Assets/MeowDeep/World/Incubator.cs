using UnityEngine;

namespace MeowDeep
{
    // A capsule that returns fallen cats. Place the Incubator prefab on a floor; its Station
    // (kind Incubator) makes it a target for the interact key. The host reads the price and the cradle.
    public sealed class Incubator : MonoBehaviour
    {
        [Tooltip("Coins a cat pays: per return of a teammate in a crew, or in advance for one return when alone.")]
        [Min(0)] public int price = 1;
        [Tooltip("Where the returned cat stands, in the capsule's local space (feet).")]
        public Vector3 cradle = new Vector3(0, .02f, 0);
        [Tooltip("Optional light that pulses while the local solo cat has paid this capsule.")]
        public Light glow;

        public int Price => Mathf.Max(0, price);
        public Vector3 Cradle => transform.TransformPoint(cradle);
        // The returned cat faces out of the capsule along its forward axis.
        public float Facing => transform.eulerAngles.y;

        void Update()
        {
            if (!glow) return;
            var game = Expedition.I;
            var local = game ? game.State.Find(game.LocalId) : null;
            bool armed = local != null && (local.rebirthPaid || local.rebirthIn > 0) &&
                (local.rebirthPoint - Cradle).sqrMagnitude < .01f;
            glow.enabled = armed;
            if (armed) glow.intensity = 1.2f + .5f * Mathf.Sin(Time.time * 3f);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(.4f, 1f, .85f, .8f);
            var feet = Cradle;
            Gizmos.DrawWireSphere(feet + Vector3.up * .25f, .25f);
            Gizmos.DrawLine(feet + Vector3.up * .25f, feet + Vector3.up * .25f + transform.forward * .6f);
        }
    }
}
