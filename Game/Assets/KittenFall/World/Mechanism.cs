using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    // A room puzzle part with an on/off state: a pressure plate, a lever or a door. Parts of one group in one
    // scene work together, so a door counts the plates and levers of its group, for example of its room.
    // The host evaluates every part and sends the states in the snapshot. Guests only show them.
    public abstract class Mechanism : MonoBehaviour
    {
        [Tooltip("Группа механизмов. Дверь учитывает плиты и рычаги своей группы в этой сцене, например одной комнаты.")]
        [SerializeField] string group = "A";

        [Header("Индикатор")]
        [Tooltip("Лампы, которые меняют материал, когда механизм включён.")]
        [SerializeField] Renderer[] lamps = new Renderer[0];
        [SerializeField] Material onMaterial, offMaterial;

        static readonly List<Mechanism> live = new List<Mechanism>();
        static readonly List<Mechanism> indexed = new List<Mechanism>();
        static Scene indexedScene;

        Vector3 spawnPosition;
        bool shown;

        public int Id { get; private set; }
        public bool Active { get; private set; }

        public string Group
        {
            get => group ?? "";
            set => group = value ?? "";
        }

        // Plates and levers are evaluated before the doors that count them.
        protected virtual int Pass => 0;

        static bool Simulated => !Expedition.I || Expedition.I.IsHost;

        protected virtual void Awake()
        {
            spawnPosition = transform.position;
            Show();
        }

        protected virtual void OnEnable() => live.Add(this);
        protected virtual void OnDisable() => live.Remove(this);

        protected virtual void OnDestroy()
        {
            if (indexed.Contains(this)) indexed.Clear();
        }

        void LateUpdate()
        {
            if (Simulated) return;
            var state = Expedition.I.State;
            if (state.scene != gameObject.scene.name || state.switches == null) return;
            Ensure(gameObject.scene);
            if (Id > 0 && Id <= state.switches.Length) Set(state.switches[Id - 1]);
        }

        // Host: the new state of this part for one step.
        protected abstract bool Evaluate(WorldState state, float dt);

        // The part changed between on and off.
        protected virtual void Switched() { }

        void Set(bool on)
        {
            if (on == Active && shown) return;
            Active = on;
            Show();
            Switched();
        }

        void Show()
        {
            shown = true;
            var material = Active ? onMaterial : offMaterial;
            if (!material || lamps == null) return;
            foreach (var lamp in lamps)
                if (lamp) lamp.sharedMaterial = material;
        }

        internal void Bind(Renderer[] lamps, Material on, Material off)
        {
            this.lamps = lamps;
            onMaterial = on;
            offMaterial = off;
            Show();
        }

        // Host and guests load the same scene, so the authored positions number the parts identically.
        static void Ensure(Scene scene)
        {
            if (indexedScene == scene && indexed.Count > 0 && indexed[0]) return;
            indexed.Clear();
            foreach (var part in live)
                if (part.gameObject.scene == scene) indexed.Add(part);
            indexed.Sort((a, b) =>
            {
                int order = a.spawnPosition.x.CompareTo(b.spawnPosition.x);
                if (order == 0) order = a.spawnPosition.z.CompareTo(b.spawnPosition.z);
                if (order == 0) order = a.spawnPosition.y.CompareTo(b.spawnPosition.y);
                return order != 0 ? order : string.CompareOrdinal(a.name, b.name);
            });
            for (int i = 0; i < indexed.Count; i++) indexed[i].Id = i + 1;
            indexedScene = scene;
        }

        // Host: every part of a freshly loaded map starts off.
        public static bool[] Collect(Scene scene)
        {
            indexed.Clear();
            Ensure(scene);
            foreach (var part in indexed) part.Set(false);
            return new bool[indexed.Count];
        }

        // Host: evaluate every part of the scene for one step and write the states into the snapshot.
        public static void Simulate(WorldState state, Scene scene, float dt)
        {
            Ensure(scene);
            if (state.switches == null || state.switches.Length != indexed.Count) state.switches = new bool[indexed.Count];
            for (int pass = 0; pass < 2; pass++)
                foreach (var part in indexed)
                {
                    if (!part || part.Pass != pass) continue;
                    part.Set(part.Evaluate(state, dt));
                    state.switches[part.Id - 1] = part.Active;
                }
        }

        // How many plates and levers of a group are in this part's scene and how many of them are on.
        protected void Count(out int pressed, out int plates, out int on, out int levers)
        {
            pressed = plates = on = levers = 0;
            foreach (var part in live)
            {
                if (!part || part.gameObject.scene != gameObject.scene || part.Group != Group) continue;
                if (part is PressurePlate)
                {
                    plates++;
                    if (part.Active) pressed++;
                }
                else if (part is PuzzleLever)
                {
                    levers++;
                    if (part.Active) on++;
                }
            }
        }
    }
}
