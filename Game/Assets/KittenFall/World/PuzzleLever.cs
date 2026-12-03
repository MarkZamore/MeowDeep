using UnityEngine;

namespace MeowDeep
{
    // A floor lever that the paws pull over. The handle is a physics prop on a hinge across the base's
    // X axis, so the host simulates it like a crate and guests follow its pose. Its centre of mass sits
    // above the hinge, so the handle falls to the end it was pulled past and stays there. The lever is on
    // while the handle leans to the base's forward side (+Z).
    [DisallowMultipleComponent]
    public sealed class PuzzleLever : Mechanism
    {
        [Header("Рычаг")]
        [Tooltip("Рукоять рычага: дочерний объект с Rigidbody, PhysicsProp и HingeJoint по оси X основания.")]
        [SerializeField] Transform handle;
        [Tooltip("Наклон рукояти вперёд (к +Z основания), после которого рычаг включается, градусы. 0 - вертикаль.")]
        [SerializeField, Range(-60f, 60f)] float switchAngle;
        [Tooltip("Насколько рукоять должна пройти угол переключения, чтобы рычаг сменил состояние, градусы.")]
        [SerializeField, Range(0f, 30f)] float deadBand = 8f;

        public Transform Handle => handle;

        // Signed lean of the handle from the base's up axis: positive towards the base's forward side.
        public float Tilt => handle ? Vector3.SignedAngle(transform.up, handle.up, transform.right) : 0f;

        protected override void Awake()
        {
            base.Awake();
            IgnoreBase();
        }

        internal void Bind(Transform handle)
        {
            this.handle = handle;
            IgnoreBase();
        }

        // The handle turns inside its base, so their colliders must not push each other apart.
        void IgnoreBase()
        {
            if (!handle) return;
            var moving = handle.GetComponentsInChildren<Collider>();
            foreach (var fixedPart in GetComponentsInChildren<Collider>())
            {
                if (fixedPart.transform.IsChildOf(handle)) continue;
                foreach (var part in moving) Physics.IgnoreCollision(fixedPart, part);
            }
        }

        protected override bool Evaluate(WorldState state, float dt) => MechanismRules.LeverOn(Tilt, Active, switchAngle, deadBand);
    }
}
