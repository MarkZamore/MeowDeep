using UnityEngine;

namespace MeowDeep
{
    // Runtime half of the speech test room opened from the main menu. The scene carries a floor door,
    // the floor gate, a lamp with a VoiceSwitch and a guarded back room. This component wakes a blind
    // guard there: it ignores sight and only follows sounds, so it shows how far the microphone carries.
    public sealed class VoiceRoom : MonoBehaviour
    {
        public const string Scene = "VoiceRoom", Phase = Scene;
        static VoiceRoom current;
        public EnemyKind guard = EnemyKind.Blind;
        WatcherBrain brain;
        WorldMap map;

        public static WatcherBrain Guard => current ? current.brain : null;

        void OnEnable()
        {
            current = this;
            map = GetComponent<WorldMap>();
        }

        void OnDisable() { if (current == this) current = null; }

        // Show where each sound reaches, as the developer console's "ai noise on" does.
        void Start() => DirectorConsole.ShowNoise(true);

        internal static void Tick(Expedition session, float dt)
        {
            if (!current || session.State.scene != current.gameObject.scene.name) return;
            current.Step(session, dt);
        }

        void Step(Expedition session, float dt)
        {
            if (!brain && map)
            {
                var body = new GameObject(guard.ToString());
                body.transform.SetParent(transform, false);
                body.transform.position = map.enemy;
                brain = body.AddComponent<WatcherBrain>();
                brain.Configure(1, guard, map.enemy, false);
            }
            if (brain) brain.Tick(session, dt);
        }
    }
}
