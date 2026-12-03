using UnityEngine;

namespace MeowDeep
{
    // A floor lever that the paws pull over. The handle is a physics prop on a hinge across the base's
    // X axis, so the host simulates it like a crate and guests follow its pose. Its centre of mass sits
    // above the hinge, so the handle falls to the end it was pulled past and stays there. The lever is on
    // while the handle leans to the base's forward side (+Z). A cat facing the lever can also throw it with
    // its voice word: the host swings the handle over and the hinge does the rest.
    [DisallowMultipleComponent]
    public sealed class PuzzleLever : Mechanism, IVoiceTarget
    {
        [Header("Рычаг")]
        [Tooltip("Рукоять рычага: дочерний объект с Rigidbody, PhysicsProp и HingeJoint по оси X основания.")]
        [SerializeField] Transform handle;
        [Tooltip("Наклон рукояти вперёд (к +Z основания), после которого рычаг включается, градусы. 0 - вертикаль.")]
        [SerializeField, Range(-60f, 60f)] float switchAngle;
        [Tooltip("Насколько рукоять должна пройти угол переключения, чтобы рычаг сменил состояние, градусы.")]
        [SerializeField, Range(0f, 30f)] float deadBand = 8f;

        [Header("Голос")]
        [Tooltip("Слово, которое перекидывает рычаг. None - рычаг не слушает голос.")]
        [SerializeField] VoiceCommand voiceWord = VoiceCommand.Pull;

        Rigidbody handleBody;
        float push;
        int pushSign;

        public Transform Handle => handle;

        public VoiceCommand VoiceWord
        {
            get => voiceWord;
            set => voiceWord = value;
        }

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
            handleBody = null;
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

        protected override void OnEnable()
        {
            base.OnEnable();
            VoiceTargets.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            VoiceTargets.Remove(this);
        }

        public Vector3 VoicePoint => handle ? handle.TransformPoint(new Vector3(0, .8f, 0)) : transform.position + Vector3.up * .5f;

        public bool Accepts(WorldState state, VoiceCommand command) =>
            voiceWord != VoiceCommand.None && command == voiceWord && handle && push <= 0;

        // Host: swing the handle towards the other side over the next steps.
        public void Obey(WorldState state, VoiceCommand command, CrewMember speaker)
        {
            if (!Accepts(state, command)) return;
            push = VoiceRules.LeverPushTime;
            pushSign = Active ? -1 : 1;
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            if (push > 0) Swing(dt);
            return MechanismRules.LeverOn(Tilt, Active, switchAngle, deadBand);
        }

        // Once the handle is well past the switch angle, its weight carries it to the stop.
        void Swing(float dt)
        {
            push -= dt;
            if (!handleBody) handleBody = handle ? handle.GetComponent<Rigidbody>() : null;
            if (!handleBody || handleBody.isKinematic || (Tilt - switchAngle) * pushSign > deadBand * 2)
            {
                push = 0;
                return;
            }
            handleBody.WakeUp();
            handleBody.angularVelocity = transform.right * (pushSign * VoiceRules.LeverPushSpeed);
        }
    }
}
