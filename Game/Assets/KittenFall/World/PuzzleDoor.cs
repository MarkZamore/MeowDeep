using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep
{
    // A door whose leaf sinks into the floor once the plates and levers of its group meet its conditions.
    // The host decides when it opens; every machine plays the same descent from that state. A leaf that
    // would rise into a cat or a loose prop waits until the doorway is clear. A door with a voice word also
    // waits for a cat facing it to say that word once its plates and levers hold.
    [DisallowMultipleComponent]
    public sealed class PuzzleDoor : Mechanism, IVoiceTarget
    {
        [Header("Условия")]
        [Tooltip("Сколько плит группы должно быть нажато. -1 - все плиты группы, 0 - плиты не нужны.")]
        [SerializeField, Min(-1)] int platesNeeded = -1;
        [Tooltip("Сколько рычагов группы должно быть включено. -1 - все рычаги группы, 0 - рычаги не нужны.")]
        [SerializeField, Min(-1)] int leversNeeded;
        [Tooltip("Однажды открывшись, дверь больше не закрывается, даже если груз сняли или рычаг вернули.")]
        [SerializeField] bool stayOpen;

        [Header("Движение")]
        [Tooltip("Створка двери: дочерний объект с коллайдером. Kinematic Rigidbody делает движение плавным для физики.")]
        [SerializeField] Transform leaf;
        [Tooltip("Насколько опускается створка, м. 0 - на высоту её коллайдера.")]
        [SerializeField, Min(0f)] float travel;
        [Tooltip("Время открытия: створка уходит сверху вниз в пол, с.")]
        [SerializeField, Min(.05f)] float openTime = 1.2f;
        [Tooltip("Время закрытия, с.")]
        [SerializeField, Min(.05f)] float closeTime = 1.6f;

        [Header("Голос")]
        [Tooltip("Слово, которое открывает дверь, когда плиты и рычаги группы выполнены. None - дверь не слушает голос. " +
            "Противоположное слово (\"закрой\" для \"открой\") закрывает её, если она не остаётся открытой.")]
        [SerializeField] VoiceCommand voiceWord = VoiceCommand.None;

        static readonly Collider[] hits = new Collider[16];

        Vector3 leafRest;
        Rigidbody leafBody;
        BoxCollider leafShape;
        NavMeshObstacle obstacle;
        float progress;
        bool warned, spoken, hushed;

        public int PlatesNeeded
        {
            get => platesNeeded;
            set => platesNeeded = Mathf.Max(-1, value);
        }

        public int LeversNeeded
        {
            get => leversNeeded;
            set => leversNeeded = Mathf.Max(-1, value);
        }

        public bool StayOpen
        {
            get => stayOpen;
            set => stayOpen = value;
        }

        public VoiceCommand VoiceWord
        {
            get => voiceWord;
            set => voiceWord = value;
        }

        // 0 = closed, 1 = fully sunk into the floor.
        public float Progress => progress;
        public Transform Leaf => leaf;
        public float Travel => travel > 0f ? travel : leafShape ? Mathf.Abs(leafShape.size.y * leaf.lossyScale.y) + .02f : 2f;

        protected override int Pass => 1;

        protected override void Awake()
        {
            base.Awake();
            Bind(leaf);
        }

        internal void Bind(Transform leaf)
        {
            this.leaf = leaf;
            if (!leaf) return;
            leafRest = leaf.localPosition;
            leafBody = leaf.GetComponent<Rigidbody>();
            leafShape = leaf.GetComponent<BoxCollider>();
            obstacle = leaf.GetComponent<NavMeshObstacle>();
            if (leafBody) leafBody.isKinematic = true;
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

        public Vector3 VoicePoint => leafShape ? leafShape.bounds.center : transform.position + Vector3.up * 1.3f;

        public bool Accepts(WorldState state, VoiceCommand command)
        {
            if (voiceWord == VoiceCommand.None || command == VoiceCommand.None) return false;
            if (command == voiceWord) return !Active && Ready();
            return command == VoiceLexicon.Opposite(voiceWord) && Active && !stayOpen;
        }

        // Host: the next evaluation opens or closes the door.
        public void Obey(WorldState state, VoiceCommand command, CrewMember speaker)
        {
            if (!Accepts(state, command)) return;
            if (command == voiceWord) spoken = true;
            else hushed = true;
        }

        bool Ready()
        {
            Count(out int pressed, out int plates, out int on, out int levers);
            return MechanismRules.DoorOpen(pressed, plates, platesNeeded, on, levers, leversNeeded, false, false);
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            Count(out int pressed, out int plates, out int on, out int levers);
            if (!warned && (platesNeeded > plates || leversNeeded > levers))
            {
                warned = true;
                Debug.LogWarning($"MeowDeep: {name} needs {platesNeeded} plates and {leversNeeded} levers, " +
                    $"but group '{Group}' has {plates} and {levers}.", this);
            }
            if (voiceWord == VoiceCommand.None)
                return MechanismRules.DoorOpen(pressed, plates, platesNeeded, on, levers, leversNeeded, Active, stayOpen);
            bool ready = MechanismRules.DoorOpen(pressed, plates, platesNeeded, on, levers, leversNeeded, false, false);
            bool open = VoiceRules.LockedDoorOpen(ready, Active, stayOpen, spoken, hushed);
            spoken = hushed = false;
            return open;
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        // Every machine: move the leaf one step towards the shown state.
        internal void Step(float dt)
        {
            if (!leaf) return;
            float goal = Active ? 1f : 0f;
            if (progress == goal) return;
            if (goal < progress && Blocked()) return;
            progress = Mathf.MoveTowards(progress, goal, dt / (Active ? openTime : closeTime));
            if (Mathf.Abs(progress - goal) < 1e-4f) progress = goal;
            var local = leafRest + Vector3.down * (Travel * MechanismRules.Ease(progress) / Mathf.Max(.0001f, Scale));
            var world = leaf.parent ? leaf.parent.TransformPoint(local) : local;
            if (leafBody && leafBody.isKinematic && leafBody.gameObject.activeInHierarchy) leafBody.MovePosition(world);
            else leaf.localPosition = local;
            if (obstacle) obstacle.enabled = progress < .5f;
        }

        // Travel is in metres; the leaf moves in its parent's space.
        float Scale => leaf.parent ? Mathf.Abs(leaf.parent.lossyScale.y) : 1f;

        // Something loose stands where the closed leaf would be.
        bool Blocked()
        {
            if (!leafShape) return false;
            var rest = leaf.parent ? leaf.parent.TransformPoint(leafRest) : leafRest;
            var centre = rest + leaf.rotation * Vector3.Scale(leafShape.center, leaf.lossyScale);
            var half = Vector3.Scale(leafShape.size, leaf.lossyScale) * .5f;
            half = new Vector3(Mathf.Abs(half.x) * .95f, Mathf.Abs(half.y) * .95f, Mathf.Abs(half.z) * .95f);
            int count = Physics.OverlapBoxNonAlloc(centre, half, hits, leaf.rotation, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.transform.IsChildOf(leaf)) continue;
                if (hit is CharacterController || hit.attachedRigidbody && !hit.attachedRigidbody.isKinematic) return true;
            }
            return false;
        }
    }
}
