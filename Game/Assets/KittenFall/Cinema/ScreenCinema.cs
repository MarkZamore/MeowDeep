using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    [DefaultExecutionOrder(-960)]
    public sealed class ScreenCinema : MonoBehaviour
    {
        const float Fade = .48f, Slide = 2.55f, Cross = .75f;
        static ScreenCinema instance;
        static int consumedFrame = -1;
        Coroutine routine;
        MenuArrival arrival;
        bool active, skip, canSkip;
        string title;
        float veil, blend;
        Color tone;
        Texture2D first, second;
        GUIStyle text;
        GUIStyle subtitleStyle;
        GUIStyle skipStyle;
        int caption = -1;
        AudioSource narrator;
        bool narrationPending;
        static readonly (string text, float seconds)[] Intro = {
            ("Давным-давно, когда мир ещё помнил первые чудеса, на земле соседствовали два королевства: светлое королевство котов, живущее магией и технологиями, и мрачное королевство крыс, тлеющее в дыму, нужде и старой зависти, что копилась годами.", 15f),
            ("Однажды, движимые этой завистью, крысиные лазутчики тайком прокрались в кошачьи владения и выкрали древние свитки и сияющие кристаллы.", 8.5f),
            ("Не зная законов кошачьей магии, крысы перекроили её в запретную силу - грубую и полную гибели -", 6f),
            ("и влили эту тьму в собственных воинов, превратив их в бессмертных чудовищ, лишённых разума.", 6f),
            ("Так разразилась война. Светлая магия котов оказалась бессильна перед натиском неубиваемых тварей. Города пылали, земли содрогались, а небеса озарило зарево гибнущего мира.", 11f),
            ("Из последних сил Совет Высших котов загнал чудовищ вместе с запретной магией глубоко под землю и запер проход могучей рунной печатью.", 8.5f),
            ("Шли столетия, давняя буря стала легендой, но старая руна всё равно требовала ухода - и её берегли коты-хранители.", 7.5f),
            ("Однажды отряд хранителей пришёл на обычный обход, не зная, что многовековая злая магия в глубинах уже подточила камень и сломала печать -", 9f),
            ("земля рухнула, утянув котов в темноту подземелья, откуда теперь оставался только один путь: найти дорогу обратно.", 7.5f),
        };
        public static bool BlocksInput => (instance && instance.active) || consumedFrame == Time.frameCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!instance) new GameObject("Проектор").AddComponent<ScreenCinema>();
        }

        void Awake()
        {
            instance = this; DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += Loaded;
        }
        void OnDestroy()
        {
            SceneManager.sceneLoaded -= Loaded;
            if (instance == this) instance = null;
        }
        void Loaded(Scene scene, LoadSceneMode _)
        {
            if (scene.name == "Intro") Run(Sequence(false,null));
        }
        void Update()
        {
            if (active && canSkip && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                skip = true;
                if (narrator) narrator.Stop();
                consumedFrame = Time.frameCount;
            }
        }

        public static void Travel(string destination, Action arrived = null)
        {
            Boot(); instance.Run(instance.CrossFloor(destination,arrived));
        }
        public static bool EnterLobby()
        {
            var camera = Camera.main;
            if (!camera || !camera.TryGetComponent<MenuArrival>(out var shot)) return false;
            Boot();
            instance.Run(instance.FlyIntoLobby(shot));
            return true;
        }

        IEnumerator FlyIntoLobby(MenuArrival shot)
        {
            arrival = shot;
            shot.Begin();
            tone = Color.black;
            yield return Animate(shot.Duration, t => veil = shot.Sample(t * shot.Duration));
            yield return SceneManager.LoadSceneAsync("Lobby");
            // ActorStage positions the player's camera in LateUpdate after the map has placed the crew.
            while (!ActorStage.PlayerCamera || Expedition.I.State.transitioning) yield return null;
            yield return null;
            yield return Animate(.16f, t => veil = 1 - t);
            ResetView();
        }

        public static void Finale(Action arrived = null)
        {
            Boot(); instance.Run(instance.Sequence(true,arrived));
        }
        public static void Cancel()
        {
            if (!instance) return;
            if (instance.routine != null) instance.StopCoroutine(instance.routine);
            instance.routine = null; instance.ResetView();
        }

        void Run(IEnumerator next)
        {
            Cancel(); active = true; routine = StartCoroutine(next);
        }
        void ResetView()
        {
            if (arrival) arrival.Restore();
            arrival = null;
            active = canSkip = skip = false;
            caption = -1;
            narrationPending = false;
            if (narrator) narrator.Stop();
            first = second = null; title = ""; veil = blend = 0;
            consumedFrame = Time.frameCount;
        }
        IEnumerator Animate(float duration, Action<float> paint, bool skippable = false)
        {
            float elapsed = 0;
            while (elapsed < duration && (!skippable || !skip))
            {
                paint(elapsed / duration);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            paint(1);
        }
        IEnumerator CrossFloor(string destination, Action arrived)
        {
            tone = Color.black;
            var lobby = WorldMap.Current;
            if (lobby && lobby.floor == 0 && lobby.lobbyDoor)
            {
                var door = lobby.lobbyDoor;
                var closed = door.localRotation;
                yield return Animate(.48f, t =>
                {
                    if (door) door.localRotation = closed * Quaternion.Euler(0, 85f * Mathf.SmoothStep(0, 1, t), 0);
                });
            }
            title = int.TryParse(destination.Replace("Floor",""),out int n) && n >= 1 && n <= 5 ? GameIdentity.Floors[n] : destination;
            yield return Animate(.7f,t=>veil=t);
            yield return new WaitForSecondsRealtime(.22f);
            yield return SceneManager.LoadSceneAsync(destination);
            arrived?.Invoke();
            title = "";
            yield return new WaitForSecondsRealtime(.22f);
            yield return Animate(.7f,t=>veil=1-t);
            ResetView();
        }
        AudioClip[] LoadNarration()
        {
            if (!narrator)
            {
                narrator = gameObject.AddComponent<AudioSource>();
                narrator.playOnAwake = false;
                narrator.spatialBlend = 0;
                narrator.bypassReverbZones = true;
            }
            narrator.outputAudioMixerGroup = Soundscape.VoiceGroup;
            var clips = new AudioClip[Intro.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                string path = $"MeowCinema/Voice/Intro{i + 1}";
                clips[i] = Resources.Load<AudioClip>(path);
                if (!clips[i]) Debug.LogWarning($"Missing intro narration: {path}", this);
            }
            return clips;
        }

        void ShowCaption(int index, AudioClip[] clips)
        {
            if (skip || caption == index) return;
            caption = index;
            narrator.Stop();
            narrator.clip = clips[index];
            narrationPending = narrator.clip != null;
        }

        IEnumerator Sequence(bool finale, Action arrived)
        {
            canSkip = true;
            tone = finale ? Color.white : Color.black;
            string story = finale ? "Final" : "Intro";
            var slides = new Texture2D[finale ? 2 : Intro.Length];
            for (int i = 0; i < slides.Length; i++)
                slides[i] = Resources.Load<Texture2D>($"MeowCinema/{story}{i + 1}");
            AudioClip[] narration = finale ? null : LoadNarration();
            AsyncOperation lobby = null;
            if (finale)
            {
                // The squad reaches the lobby independently of each local presentation.
                lobby = SceneManager.LoadSceneAsync("Lobby");
                if (lobby != null) lobby.completed += _ => arrived?.Invoke();
                yield return Animate(Fade,t=>veil=t,true);
            }
            first = slides[0];
            if (!finale) ShowCaption(0, narration);
            yield return Animate(Fade,t=>veil=1-t,true);
            yield return Animate(finale ? Slide : Intro[0].seconds,_=>{},true);
            for (int i = 1; i < slides.Length && !skip; i++)
            {
                second = slides[i];
                yield return Animate(Cross,t=>{
                    blend = t;
                    if (!finale && t >= .5f) ShowCaption(i, narration);
                },true);
                first = second;
                second = null;
                blend = 0;
                yield return Animate(finale ? Slide : Intro[i].seconds,_=>{},true);
            }
            yield return Animate(Fade,t=>veil=t,true);
            first = second = null;
            if (!finale) narrator.Stop();
            if (finale)
            {
                if (lobby != null && !lobby.isDone) yield return lobby;
            }
            else yield return SceneManager.LoadSceneAsync("Menu");
            if (!skip) yield return Animate(Fade,t=>veil=1-t,true);
            ResetView();
        }
        void OnGUI()
        {
            if (!active) return;
            int oldDepth = GUI.depth; Color oldColor = GUI.color;
            GUI.depth = -9000;
            var rect = new Rect(0,0,Screen.width,Screen.height);
            if (first)
            {
                GUI.color = Color.white; GUI.DrawTexture(rect,first,ScaleMode.ScaleAndCrop);
                if (second && blend>0) { GUI.color = new Color(1,1,1,blend); GUI.DrawTexture(rect,second,ScaleMode.ScaleAndCrop); }
            }
            if (first && caption >= 0)
            {
                subtitleStyle ??= new GUIStyle(GUI.skin.label) { font = GameTypography.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true };
                subtitleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Mathf.Min(Screen.height / 30f, Screen.width / 45f)));
                subtitleStyle.normal.textColor = Color.white;
                string line = Intro[caption].text;
                float width = rect.width * .88f;
                float height = subtitleStyle.CalcHeight(new GUIContent(line), width);
                float pad = subtitleStyle.fontSize * .5f;
                var box = new Rect((rect.width-width)/2, rect.height*.95f-height-pad, width, height);
                float offset = Mathf.Max(1, subtitleStyle.fontSize * .075f);
                GUI.color = new Color(0,0,0,.95f);
                GUI.Label(new Rect(box.x+offset,box.y+offset,width,height),line,subtitleStyle);
                GUI.color = Color.white;
                GUI.Label(box,line,subtitleStyle);
                if (narrationPending && !skip && veil < 1 && Event.current.type == EventType.Repaint)
                {
                    narrationPending = false;
                    narrator.Play();
                }
                skipStyle ??= new GUIStyle(subtitleStyle) { alignment = TextAnchor.UpperRight, wordWrap = false };
                skipStyle.fontSize = Mathf.Max(12, subtitleStyle.fontSize * 3 / 4);
                const string hint = "Нажмите ESC, чтобы пропустить";
                var corner = new Rect(0, pad, rect.width - pad * 2, skipStyle.lineHeight + pad);
                GUI.color = Color.black;
                GUI.Label(new Rect(corner.x+offset,corner.y+offset,corner.width,corner.height),hint,skipStyle);
                GUI.color = Color.white;
                GUI.Label(corner,hint,skipStyle);
            }
            if (veil > 0)
            {
                GUI.color = new Color(tone.r,tone.g,tone.b,veil);
                GUI.DrawTexture(rect,Texture2D.whiteTexture);
            }
            if (!string.IsNullOrEmpty(title))
            {
                text ??= new GUIStyle(GUI.skin.label) {font=GameTypography.Font,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
                text.fontSize = Mathf.Clamp(Screen.height/18,18,84);
                text.normal.textColor = Color.white;
                GUI.color = new Color(1,1,1,Mathf.Clamp01(veil*2));
                GUI.Label(rect,title,text);
            }
            GUI.color = oldColor; GUI.depth = oldDepth;
        }
    }
}
