using UnityEngine;

namespace MeowDeep
{
    // A weather vane of a compass puzzle. A cat aiming at it presses E and the arrow turns one point clockwise.
    // The vane is on while the arrow points at its answer. North is the vane's own +Z axis, so a compass on the
    // floor of the same prefab stays true wherever the prefab is turned. The host keeps the heading and sends it
    // in the snapshot; every machine swings the arrow to it.
    [DisallowMultipleComponent]
    public sealed class WeatherVane : Mechanism
    {
        static readonly string[] names =
            { "Север", "Северо-восток", "Восток", "Юго-восток", "Юг", "Юго-запад", "Запад", "Северо-запад" };

        [Header("Флюгер")]
        [Tooltip("Поворотная стрелка. Она вращается вокруг своей оси Y, при повороте 0 смотрит на север (+Z флюгера).")]
        [SerializeField] Transform arrow;
        [Tooltip("Куда смотрит стрелка в начале этажа.")]
        [SerializeField] Compass start = Compass.South;
        [Tooltip("Верное направление: флюгер включён, пока стрелка смотрит сюда.")]
        [SerializeField] Compass answer = Compass.North;
        [Tooltip("Восемь направлений вместо четырёх: каждое нажатие E поворачивает стрелку на 45°, а не на 90°.")]
        [SerializeField] bool diagonals;
        [Tooltip("Время поворота стрелки на одно деление, с.")]
        [SerializeField, Min(.05f)] float turnTime = .35f;

        Quaternion arrowRest = Quaternion.identity;
        Compass heading;
        float shownBearing;
        bool placed;

        public Compass Heading => heading;
        public Compass Answer
        {
            get => answer;
            set => answer = MechanismRules.Snap(value, diagonals);
        }

        public bool Diagonals
        {
            get => diagonals;
            set => diagonals = value;
        }

        public Transform Arrow => arrow;
        public static string Name(Compass point) => names[(int)point & 7];

        protected override int Value => (int)heading;

        protected override void Awake()
        {
            heading = MechanismRules.Snap(start, diagonals);
            base.Awake();
            Bind(arrow);
        }

        internal void Bind(Transform arrow)
        {
            this.arrow = arrow;
            if (arrow) arrowRest = arrow.localRotation;
            placed = false;
            Present(0f);
        }

        // Host: the arrow moves one point clockwise. Returns false if the vane has no arrow.
        public bool Turn()
        {
            if (!arrow) return false;
            heading = MechanismRules.NextHeading(heading, diagonals);
            return true;
        }

        // Host and tests: point the arrow straight at a heading.
        public void Point(Compass point) => heading = MechanismRules.Snap(point, diagonals);

        protected override void Receive(int value) => heading = MechanismRules.Snap((Compass)value, true);

        protected override bool Evaluate(WorldState state, float dt) => heading == MechanismRules.Snap(answer, diagonals);

        void Update() => Present(Time.deltaTime);

        // Every machine: swing the drawn arrow towards the heading.
        void Present(float dt)
        {
            if (!arrow) return;
            float goal = MechanismRules.Bearing(heading);
            float speed = (diagonals ? 45f : 90f) / Mathf.Max(.05f, turnTime);
            shownBearing = placed ? Mathf.MoveTowardsAngle(shownBearing, goal, speed * dt) : goal;
            placed = true;
            arrow.localRotation = Quaternion.Euler(0f, shownBearing, 0f) * arrowRest;
        }

        void OnDrawGizmosSelected()
        {
            var up = transform.up * 2.2f;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position + up, transform.position + up + transform.forward);
            Gizmos.color = Color.green;
            var right = Quaternion.AngleAxis(MechanismRules.Bearing(answer), transform.up) * transform.forward;
            Gizmos.DrawLine(transform.position + up, transform.position + up + right * .8f);
        }
    }
}
