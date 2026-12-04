using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    public sealed class Soundscape : MonoBehaviour
    {
        static Soundscape instance;
        AudioMixer mixer;
        AudioMixerGroup worldGroup;
        AudioSource menu, depths, room, buttons;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        float menuTarget, depthsTarget;
        public static AudioMixerGroup VoiceGroup { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!instance) new GameObject("Звук MeowDeep").AddComponent<Soundscape>();
        }

        void Awake()
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
            mixer = Resources.Load<AudioMixer>("MeowAudio/MeowDeep");
            worldGroup = Group("World");
            VoiceGroup = Group("Voice");
            menu = Source("Дежурная смена", "music/menu-loop", Group("Music"));
            depths = Source("Нижние ярусы", "music/dungeon-loop", Group("Music"));
            room = Source("Воздух", "ambience/room-tone", worldGroup);
            buttons = Source("Пульт", null, Group("Interface"));
            SceneManager.sceneLoaded += Change;
        }
        void Start() { ApplyLevels(); }
        void OnDestroy()
        {
            SceneManager.sceneLoaded -= Change;
            if (instance == this) { instance = null; VoiceGroup = null; }
        }

        AudioMixerGroup Group(string name)
        {
            if (!mixer) return null;
            var groups = mixer.FindMatchingGroups(name);
            return groups.Length > 0 ? groups[0] : null;
        }

        AudioClip Clip(string path)
        {
            if (!clips.TryGetValue(path, out var clip))
                clips[path] = clip = Resources.Load<AudioClip>("MeowAudio/" + path);
            return clip;
        }

        AudioSource Source(string title, string track, AudioMixerGroup group)
        {
            var child = new GameObject(title);
            child.transform.SetParent(transform);
            var speaker = child.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.outputAudioMixerGroup = group;
            if (track != null) { speaker.clip = Clip(track); speaker.loop = true; speaker.volume = 0; }
            return speaker;
        }

        static void Level(AudioMixer mix, string name, float gain) =>
            mix.SetFloat(name+"Level", gain <= .0001f ? -80 : 20*Mathf.Log10(Mathf.Clamp01(gain)));

        public static void ApplyLevels()
        {
            if (!instance || !instance.mixer) return;
            var p = GameSettings.Data;
            Level(instance.mixer,"Master",p.masterVolume);
            Level(instance.mixer,"Music",p.musicVolume);
            Level(instance.mixer,"World",p.worldVolume);
            Level(instance.mixer,"Voice",p.voiceVolume);
            Level(instance.mixer,"Interface",p.uiVolume);
        }

        void Change(Scene scene, LoadSceneMode mode)
        {
            bool dungeon = scene.name.StartsWith("Floor");
            menuTarget = scene.name == "Menu" || scene.name == "Lobby" ? .84f : 0;
            depthsTarget = dungeon ? .76f : 0;
            room.Stop();
            room.volume = scene.name switch
            {
                "Lobby" => .19f,
                "Floor1" => .29f,
                "Floor2" => .17f,
                "Floor3" => .34f,
                "Floor4" => .46f,
                "Floor5" => .26f,
                _ => 0
            };
            if (room.volume > 0 && room.clip) room.Play();
        }
        void Update() { Fade(menu,menuTarget); Fade(depths,depthsTarget); }
        static void Fade(AudioSource source, float target)
        {
            if (target > 0 && source.clip && !source.isPlaying) source.Play();
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime*.65f);
            if (source.isPlaying && source.volume == 0 && target == 0) source.Stop();
        }
        void Blip(string path)
        {
            var clip = Clip("ui/ui-"+path);
            if (clip) buttons.PlayOneShot(clip);
        }

        static void World(string path, Vector3 pos, float gain)
        {
            if (!instance) return;
            var clip = instance.Clip("sfx/"+path);
            if (!clip) return;
            var obj = new GameObject(path);
            obj.transform.position = pos;
            var source = obj.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = instance.worldGroup;
            source.spatialBlend = 1;
            source.minDistance = 1.3f;
            source.maxDistance = 17;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.PlayOneShot(clip,gain);
            Destroy(obj,clip.length+.15f);
        }

        public static void Hover() { if (instance) instance.Blip("hover"); }
        public static void Click() { if (instance) instance.Blip("click"); }
        public static void Step(Vector3 p, int seq) => World("step-stone-0"+(Mathf.Abs(seq%3)+1),p,.55f);
        public static void Alert(Vector3 p) => World("enemy-alert",p,.9f);
        public static void Pickup(Vector3 p) => World("ingredient-pickup",p,.85f);
        // Placeholder impact of a dropped or thrown item until it has its own clip.
        public static void Thud(Vector3 p, float gain) => World("step-stone-0"+(Mathf.Abs(Mathf.RoundToInt(p.x*7+p.z*3)%3)+1),p,Mathf.Clamp01(gain));
        // A door torn off its hinges: splintering wood and a heavy knock.
        public static void DoorBreak(Vector3 p) => World("door-break",p,1f);

        public static AudioSource AttachBell(GameObject item)
        {
            if (!instance) return null;
            var source = item.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = instance.Clip("sfx/relic-bell");
            source.outputAudioMixerGroup = instance.worldGroup;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 1.3f;
            source.maxDistance = 12;
            source.dopplerLevel = 0;
            source.volume = .82f;
            return source;
        }
    }
}
