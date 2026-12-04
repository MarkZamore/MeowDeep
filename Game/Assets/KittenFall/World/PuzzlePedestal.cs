using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    // The pedestal of a room puzzle. The artifact of the floor starts on it under a cage, and a cat cannot take
    // it until the plates, levers and vanes of the pedestal's group meet its conditions. Then the cage sinks into
    // the pedestal and stays down for the rest of the floor. Moving the pedestal in the Editor moves the artifact:
    // the host places it on the pedestal when the floor loads and returns it there when it is lost.
    [DisallowMultipleComponent]
    public sealed class PuzzlePedestal : Mechanism
    {
        [Header("Артефакт")]
        [Tooltip("Какой артефакт лежит на пьедестале. 0 - артефакт этого этажа, 1-5 - артефакт с этим номером.")]
        [SerializeField, Range(0, 5)] int artifact;
        [Tooltip("Точка, где лежит артефакт: центр предмета.")]
        [SerializeField] Transform spot;

        [Header("Условия")]
        [Tooltip("Сколько плит группы должно быть нажато. -1 - все плиты группы, 0 - плиты не нужны. " +
            "Ложные плиты группы в любом случае должны оставаться свободными.")]
        [SerializeField, Min(-1)] int platesNeeded = -1;
        [Tooltip("Сколько рычагов группы должно быть включено. -1 - все рычаги группы, 0 - рычаги не нужны.")]
        [SerializeField, Min(-1)] int leversNeeded;
        [Tooltip("Сколько флюгеров группы должно смотреть в верную сторону. -1 - все флюгеры группы, 0 - флюгеры не нужны.")]
        [SerializeField, Min(-1)] int vanesNeeded = -1;

        [Header("Клетка")]
        [Tooltip("Клетка над артефактом: дочерний объект с коллайдером. Пока она поднята, взгляд и лапы до артефакта не достают.")]
        [SerializeField] Transform cage;
        [Tooltip("Насколько опускается клетка, м. 0 - на высоту её коллайдера.")]
        [SerializeField, Min(0f)] float travel;
        [Tooltip("Время, за которое клетка уходит в пьедестал, с.")]
        [SerializeField, Min(.05f)] float openTime = 1.4f;

        static readonly List<PuzzlePedestal> all = new List<PuzzlePedestal>();

        Vector3 cageRest;
        Rigidbody cageBody;
        BoxCollider cageShape;
        float progress;

        protected override int Pass => 1;

        public Vector3 Spot => spot ? spot.position : transform.position + Vector3.up * 1.2f;
        public Transform Cage => cage;
        // 0 = the cage is up, 1 = it has sunk into the pedestal.
        public float Progress => progress;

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

        public int VanesNeeded
        {
            get => vanesNeeded;
            set => vanesNeeded = Mathf.Max(-1, value);
        }

        // The artifact number this pedestal holds in its scene, or 0 when it holds none.
        public int Artifact
        {
            get
            {
                if (artifact > 0) return artifact;
                var map = WorldMap.Current;
                return map && map.gameObject.scene == gameObject.scene && map.floor is >= 1 and <= 5 ? map.floor : 0;
            }
            set => artifact = Mathf.Clamp(value, 0, 5);
        }

        protected override void Awake()
        {
            base.Awake();
            Bind(spot, cage);
        }

        internal void Bind(Transform spot, Transform cage)
        {
            this.spot = spot;
            this.cage = cage;
            if (!cage) return;
            cageRest = cage.localPosition;
            cageBody = cage.GetComponent<Rigidbody>();
            cageShape = cage.GetComponent<BoxCollider>();
            if (cageBody) cageBody.isKinematic = true;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            all.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            all.Remove(this);
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            var group = Count();
            WarnIfShort(group, platesNeeded, leversNeeded, vanesNeeded);
            return MechanismRules.Latched(released || MechanismRules.Met(group, platesNeeded, leversNeeded, vanesNeeded), Active);
        }

        bool released;

        // Host, for testing: opens every closed pedestal of the scene on the next step as if its puzzle were solved.
        // Returns how many were closed.
        public static int ReleaseAll(Scene scene)
        {
            int count = 0;
            foreach (var pedestal in all)
                if (pedestal && pedestal.gameObject.scene == scene && !pedestal.Active && !pedestal.released)
                {
                    pedestal.released = true;
                    count++;
                }
            return count;
        }

        // The pedestal of a scene that holds this artifact, or null.
        public static PuzzlePedestal Holding(int relic, Scene scene)
        {
            if (relic <= 0) return null;
            foreach (var pedestal in all)
                if (pedestal && pedestal.gameObject.scene == scene && pedestal.Artifact == relic) return pedestal;
            return null;
        }

        // The artifact rests on a pedestal whose puzzle is not solved yet.
        public static bool Locks(Relic item)
        {
            if (item == null || item.loose || !string.IsNullOrEmpty(item.owner) || !WorldMap.Current) return false;
            var pedestal = Holding(item.id, WorldMap.Current.gameObject.scene);
            return pedestal && !pedestal.Active && (item.position - pedestal.Spot).sqrMagnitude < .25f;
        }

        void FixedUpdate() => Step(Time.fixedDeltaTime);

        // Every machine: lower the cage one step once the host has opened the pedestal.
        internal void Step(float dt)
        {
            if (!cage) return;
            float goal = Active ? 1f : 0f;
            if (progress == goal) return;
            progress = Mathf.MoveTowards(progress, goal, dt / openTime);
            if (Mathf.Abs(progress - goal) < 1e-4f) progress = goal;
            float depth = (travel > 0f ? travel : CageHeight) * MechanismRules.Ease(progress);
            var local = cageRest + Vector3.down * (depth / Mathf.Max(.0001f, Scale));
            var world = cage.parent ? cage.parent.TransformPoint(local) : local;
            if (cageBody && cageBody.isKinematic && cageBody.gameObject.activeInHierarchy) cageBody.MovePosition(world);
            else cage.localPosition = local;
        }

        float CageHeight => cageShape ? Mathf.Abs(cageShape.size.y * cage.lossyScale.y) + .02f : .6f;
        float Scale => cage.parent ? Mathf.Abs(cage.parent.lossyScale.y) : 1f;

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, .8f, .2f, .8f);
            Gizmos.DrawWireSphere(Spot, .2f);
        }
    }
}
