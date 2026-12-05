using UnityEngine;

namespace MeowDeep
{
    // A bridge that swings around a vertical pivot when the levers of its group are pulled, and swings back when
    // they are returned. The deck is a child with a kinematic body whose origin is the pivot. It starts to turn
    // only while no cat and no loose prop stands on it, and once started it finishes the turn. The host decides
    // when it turns; every machine plays the same swing from that state.
    [DisallowMultipleComponent]
    public sealed class PuzzleBridge : Mechanism
    {
        [Header("Условия")]
        [Tooltip("Сколько рычагов группы должно быть включено, чтобы мост повернулся. -1 - все рычаги группы.")]
        [SerializeField, Min(-1)] int leversNeeded = -1;
        [Tooltip("Сколько плит группы должно быть нажато. 0 - плиты на мост не влияют.")]
        [SerializeField, Min(-1)] int platesNeeded;

        [Header("Поворот")]
        [Tooltip("Поворотная часть моста: дочерний объект с кинематическим Rigidbody, его начало координат - ось поворота.")]
        [SerializeField] Transform deck;
        [Tooltip("Угол поворота вокруг оси Y, градусы. Отрицательный - против часовой стрелки, если смотреть сверху.")]
        [SerializeField, Range(-180f, 180f)] float angle = -90f;
        [Tooltip("Время поворота, с.")]
        [SerializeField, Min(.1f)] float turnTime = 2.5f;
        [Tooltip("Высота над настилом, в которой мост замечает котов и ящики, м.")]
        [SerializeField, Min(.1f)] float clearance = 1.6f;

        static readonly Collider[] hits = new Collider[32];

        Quaternion deckRest = Quaternion.identity;
        Rigidbody deckBody;
        Collider[] deckShapes = new Collider[0];
        float progress;

        protected override int Pass => 1;

        public Transform Deck => deck;
        // 0 = at rest, 1 = turned by the full angle.
        public float Progress => progress;

        public int LeversNeeded
        {
            get => leversNeeded;
            set => leversNeeded = Mathf.Max(-1, value);
        }

        public int PlatesNeeded
        {
            get => platesNeeded;
            set => platesNeeded = Mathf.Max(-1, value);
        }

        protected override void Awake()
        {
            base.Awake();
            Bind(deck);
        }

        internal void Bind(Transform deck)
        {
            this.deck = deck;
            if (!deck) return;
            deckRest = deck.localRotation;
            deckBody = deck.GetComponent<Rigidbody>();
            deckShapes = deck.GetComponentsInChildren<Collider>();
            if (deckBody) deckBody.isKinematic = true;
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            var group = Count();
            WarnIfShort(group, platesNeeded, leversNeeded, 0);
            bool wanted = MechanismRules.Met(group, platesNeeded, leversNeeded, 0);
            bool settled = progress == (Active ? 1f : 0f);
            return MechanismRules.BridgeTurned(wanted, Active, settled, wanted != Active && settled && Occupied());
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        // Every machine: turn the deck one step towards the shown state.
        internal void Step(float dt)
        {
            if (!deck) return;
            float goal = Active ? 1f : 0f;
            if (progress == goal) return;
            progress = Mathf.MoveTowards(progress, goal, dt / turnTime);
            if (Mathf.Abs(progress - goal) < 1e-4f) progress = goal;
            var local = Quaternion.Euler(0f, angle * MechanismRules.Ease(progress), 0f) * deckRest;
            var world = deck.parent ? deck.parent.rotation * local : local;
            if (deckBody && deckBody.isKinematic && deckBody.gameObject.activeInHierarchy) deckBody.MoveRotation(world);
            else deck.localRotation = local;
        }

        // A cat or a loose prop stands on the deck or in the air just above it.
        internal bool Occupied()
        {
            foreach (var shape in deckShapes)
            {
                if (!shape || !shape.enabled || shape.isTrigger || shape is not BoxCollider box) continue;
                // The air over this part of the deck, in the part's own frame.
                var scale = box.transform.lossyScale;
                var size = Vector3.Scale(box.size, scale);
                size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                var top = box.transform.TransformPoint(box.center) + box.transform.up * (size.y * .5f);
                // A little inside the edges, so a crate resting on the bank beside the deck does not count.
                var half = new Vector3(Mathf.Max(.01f, size.x * .5f - .05f), clearance * .5f, Mathf.Max(.01f, size.z * .5f - .05f));
                int count = Physics.OverlapBoxNonAlloc(top + box.transform.up * half.y, half, hits, box.transform.rotation,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if (hit.transform.IsChildOf(deck)) continue;
                    if (hit is CharacterController || hit.attachedRigidbody && !hit.attachedRigidbody.isKinematic) return true;
                }
            }
            return false;
        }
    }
}
