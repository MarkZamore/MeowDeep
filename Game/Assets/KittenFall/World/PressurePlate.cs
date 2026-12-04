using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // A floor plate that is pressed while enough weight rests on it: a crate, a stack or, if allowed, a cat.
    // The box collider on the root is the plate. The host weighs the loose bodies lying on its top.
    // A decoy plate is a wrong answer: pressing it keeps its group unsolved.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PressurePlate : Mechanism
    {
        [Header("Плита")]
        [Tooltip("Сколько килограммов должно лежать на плите, чтобы она нажалась. Лёгкий ящик весит 6 кг.")]
        [SerializeField, Min(.1f)] float minWeight = 5f;
        [Tooltip("Сколько килограммов добавляет кот, стоящий на плите. 0 - плиту нажимают только предметы.")]
        [SerializeField, Min(0f)] float catWeight;
        [Tooltip("Ложная плита: дверь, мост и пьедестал группы не считают её среди нужных плит, а пока она нажата, " +
            "условия группы не выполнены.")]
        [SerializeField] bool decoy;
        [Tooltip("Сколько секунд плита остаётся нажатой после того, как груз сняли. Не даёт ей мигать, пока ящик качается.")]
        [SerializeField, Min(0f)] float releaseDelay = .25f;
        [Tooltip("Верх плиты, который опускается при нажатии.")]
        [SerializeField] Transform top;
        [Tooltip("Насколько опускается верх нажатой плиты, м.")]
        [SerializeField, Min(0f)] float sink = .025f;

        const float Sense = .15f, Margin = .03f;
        static readonly Collider[] hits = new Collider[32];
        static readonly HashSet<Rigidbody> weighed = new HashSet<Rigidbody>();

        BoxCollider pad;
        Vector3 topRest;
        float unloaded;

        public float MinWeight
        {
            get => minWeight;
            set => minWeight = Mathf.Max(.1f, value);
        }

        public bool Decoy
        {
            get => decoy;
            set => decoy = value;
        }

        public float CatWeight
        {
            get => catWeight;
            set => catWeight = Mathf.Max(0f, value);
        }

        BoxCollider Pad => pad ? pad : pad = GetComponent<BoxCollider>();

        protected override void Awake()
        {
            if (top) topRest = top.localPosition;
            base.Awake();
        }

        internal void Bind(Transform top)
        {
            this.top = top;
            topRest = top ? top.localPosition : Vector3.zero;
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            if (MechanismRules.Pressed(Load(state), minWeight))
            {
                unloaded = 0f;
                return true;
            }
            unloaded += dt;
            return Active && unloaded < releaseDelay;
        }

        protected override void Switched()
        {
            if (top) top.localPosition = topRest + (Active ? Vector3.down * sink : Vector3.zero);
        }

        // The weight resting on the top: every loose rigid body touching a thin layer above it, once each.
        internal float Load(WorldState state)
        {
            var size = Pad.size;
            var scale = transform.lossyScale;
            var centre = transform.TransformPoint(Pad.center + Vector3.up * (size.y * .5f)) + transform.up * (Sense * .5f);
            var half = new Vector3(Mathf.Max(.01f, Mathf.Abs(size.x * scale.x) * .5f - Margin), Sense * .5f,
                Mathf.Max(.01f, Mathf.Abs(size.z * scale.z) * .5f - Margin));
            int count = Physics.OverlapBoxNonAlloc(centre, half, hits, transform.rotation, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float load = 0f;
            weighed.Clear();
            for (int i = 0; i < count; i++)
            {
                var body = hits[i].attachedRigidbody;
                if (body && !body.isKinematic && weighed.Add(body)) load += body.mass;
            }
            if (catWeight > 0f && state?.crew != null)
                foreach (var member in state.crew)
                    if (member != null && member.hp > 0 && OnTop(member.position, centre, half)) load += catWeight;
            return load;
        }

        bool OnTop(Vector3 feet, Vector3 centre, Vector3 half)
        {
            var local = Quaternion.Inverse(transform.rotation) * (feet - centre);
            return Mathf.Abs(local.x) <= half.x + Margin && Mathf.Abs(local.z) <= half.z + Margin &&
                local.y >= -half.y - .05f && local.y <= half.y + .2f;
        }
    }
}
