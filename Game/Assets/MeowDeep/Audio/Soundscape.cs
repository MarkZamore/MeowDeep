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
        AudioMixerGroup worldGroup, musicGroup, interfaceGroup;
        AudioSource menu, depths, room, buttons, merchant, liftRide, liftCue;
        AudioReverbZone reverb;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        float menuTarget, depthsTarget, liftTarget;
        float nextDiscovery;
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
            musicGroup = Group("Music");
            interfaceGroup = Group("Interface");
            menu = Source("Дежурная смена", "music/menu-loop", musicGroup);
            depths = Source("Нижние ярусы", "music/dungeon-loop", musicGroup);
            room = Source("Воздух", "ambience/room-tone", worldGroup);
            buttons = Source("Пульт", null, interfaceGroup);
            liftRide = Source("Лифт", "sfx/lift-ride", worldGroup);
            liftCue = Source("Лифт: старт и остановка", null, worldGroup);
            reverb = new GameObject("Акустика этажа").AddComponent<AudioReverbZone>();
            reverb.transform.SetParent(transform, false);
            reverb.minDistance = 1f;
            reverb.maxDistance = 2f;
            reverb.reverbPreset = AudioReverbPreset.Off;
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
            speaker.bypassReverbZones = true;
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
            reverb.reverbPreset = scene.name switch
            {
                "Lobby" => AudioReverbPreset.Room,
                "Floor1" or "Floor2" => AudioReverbPreset.StoneCorridor,
                "Floor3" or "Floor5" => AudioReverbPreset.Stoneroom,
                "Floor4" => AudioReverbPreset.Cave,
                _ => AudioReverbPreset.Off
            };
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
            DiscoverSources(FindObjectsInactive.Include);
        }
        void Update()
        {
            Fade(menu,menuTarget); Fade(depths,depthsTarget);
            if (liftTarget > 0 && liftRide.clip && !liftRide.isPlaying) liftRide.Play();
            liftRide.volume = Mathf.MoveTowards(liftRide.volume, liftTarget, Time.unscaledDeltaTime * 1.6f);
            if (liftRide.isPlaying && liftRide.volume == 0 && liftTarget == 0) liftRide.Stop();
        }
        void LateUpdate()
        {
            var listener = SpeakerRoute.Listener;
            reverb.enabled = listener && reverb.reverbPreset != AudioReverbPreset.Off;
            if (reverb.enabled) reverb.transform.position = listener.transform.position;
            if (Time.unscaledTime >= nextDiscovery) DiscoverSources();
        }

        void DiscoverSources(FindObjectsInactive inactive = FindObjectsInactive.Exclude)
        {
            nextDiscovery = Time.unscaledTime + .2f;
            foreach (var source in FindObjectsByType<AudioSource>(inactive, FindObjectsSortMode.None))
            {
                var scene = source.gameObject.scene.name;
                if (scene != "Lobby" && !scene.StartsWith("Floor", System.StringComparison.Ordinal)) continue;
                AdoptSource(source);
            }
        }

        internal static void AdoptWorldSources(GameObject worldObject)
        {
            if (!instance) return;
            foreach (var source in worldObject.GetComponentsInChildren<AudioSource>(true))
                instance.AdoptSource(source);
        }

        void AdoptSource(AudioSource source)
        {
            if (source.TryGetComponent<WorldAcoustics>(out var acoustics) && acoustics.Contains(source)) return;
            var group = source.outputAudioMixerGroup;
            if (group && (group == musicGroup || group == interfaceGroup || group == VoiceGroup)) return;
            if (source.GetComponentInParent<Canvas>(true) || source.GetComponentInParent<AudioListener>(true)) return;

            // Preserve ranges authored for 3D sources. A plain AudioSource starts with a 500 m range.
            if (source.spatialBlend <= 0f && source.maxDistance >= 500f)
            {
                source.maxDistance = 17f;
                source.rolloffMode = AudioRolloffMode.Linear;
            }
            if (!group) source.outputAudioMixerGroup = worldGroup;
            source.spatialBlend = 1f;
            source.reverbZoneMix *= .28f;
            BindAcoustics(source, source.volume);
        }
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

        static void World(string path, Vector3 pos, float gain, float near, float far, float pitch = 1f)
        {
            if (!instance) return;
            var clip = instance.Clip("sfx/"+path);
            if (!clip) return;
            var listener = SpeakerRoute.Listener;
            if (listener && (listener.transform.position - pos).sqrMagnitude >= far * far) return;
            var obj = new GameObject(path);
            obj.transform.position = pos;
            var source = obj.AddComponent<AudioSource>();
            ConfigureWorld(source, gain, near, far);
            source.pitch = pitch;
            source.clip = clip;
            source.Play();
            Destroy(obj, clip.length / pitch + .15f);
        }

        public static void Hover() { if (instance) instance.Blip("hover"); }
        public static void Click() { if (instance) instance.Blip("click"); }
        public static void PositionVoice(AudioSource source, bool positional)
        {
            source.spatialBlend = positional ? 1f : 0f;
            WorldAcoustics.SetBinaural(source, positional);
        }

        static string StepClip(int seq) => "step-stone-0" + (Mathf.Abs(seq % 3) + 1);
        public static void Step(Vector3 p, int seq) => World(StepClip(seq), p + Vector3.up * .2f, .55f, 1.2f, 13f);
        public static void EnemyStep(Vector3 p, int seq) => World(StepClip(seq), p + Vector3.up * .2f, .72f, 1.3f, 17f, .76f);
        public static void Alert(Vector3 p) => World("enemy-alert", p + Vector3.up * .9f, .9f, 2f, 23f);
        public static void Pickup(Vector3 p) => World("ingredient-pickup", p, .85f, 1f, 9f);
        // Placeholder impact of a dropped or thrown item until it has its own clip.
        public static void Thud(Vector3 p, float gain) => World(StepClip(Mathf.RoundToInt(p.x * 7 + p.z * 3)), p, Mathf.Clamp01(gain), 1.2f, 15f);
        // The lift between floors: it starts and hums while the next floor loads (ScreenCinema), then stops.
        public static void LiftDeparts()
        {
            if (!instance) return;
            instance.LiftCue("sfx/lift-start");
            instance.liftTarget = .8f;
        }
        public static void LiftArrives()
        {
            if (!instance) return;
            instance.liftTarget = 0;
            instance.LiftCue("sfx/lift-stop");
        }
        void LiftCue(string path)
        {
            var clip = Clip(path);
            if (clip) liftCue.PlayOneShot(clip);
        }
        // A door torn off its hinges: splintering wood and a heavy knock.
        public static void DoorBreak(Vector3 p) => World("door-break", p, 1f, 2f, 23f);
        // The altar ritual of the fifth floor: "wake" when the five artifacts rise, "word" for a new word,
        // "miss" for a mistake and "done" when the last artifact appears.
        public static void Ritual(string cue, Vector3 p) => World("ritual-" + cue, p + Vector3.up * .6f, .95f, 3f, 26f);

        // A shopkeeper's voiced line from their head; a new line cuts off the previous one. Returns the clip length.
        public static float MerchantVoice(string path, Vector3 pos)
        {
            if (!instance || path == null) return 0;
            var clip = instance.Clip(path);
            if (!clip) return 0;
            if (instance.merchant) Destroy(instance.merchant.gameObject);
            var obj = new GameObject("Реплика торговца");
            obj.transform.position = pos;
            instance.merchant = obj.AddComponent<AudioSource>();
            ConfigureWorld(instance.merchant, 1f, 2.5f, 18f);
            instance.merchant.clip = clip;
            instance.merchant.Play();
            Destroy(obj, clip.length + .15f);
            return clip.length;
        }

        public static AudioSource AttachBell(GameObject item)
        {
            if (!instance) return null;
            var source = item.AddComponent<AudioSource>();
            source.clip = instance.Clip("sfx/relic-bell");
            ConfigureWorld(source, .82f, 1.3f, 14f);
            return source;
        }

        static void ConfigureWorld(AudioSource source, float gain, float near, float far)
        {
            source.playOnAwake = false;
            source.outputAudioMixerGroup = instance.worldGroup;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = near;
            source.maxDistance = far;
            source.dopplerLevel = 0;
            source.reverbZoneMix = .28f;
            BindAcoustics(source, gain);
        }

        static void BindAcoustics(AudioSource source, float gain)
        {
            if (!source.TryGetComponent<WorldAcoustics>(out var acoustics))
                acoustics = source.gameObject.AddComponent<WorldAcoustics>();
            acoustics.Bind(source, gain);
        }
    }
}
