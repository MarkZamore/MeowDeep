using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace MeowDeep
{
    [DefaultExecutionOrder(-960)]
    public sealed partial class ScreenCinema : MonoBehaviour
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
        int introIncoming = -1;
        AsyncOperation introMenu;
        AudioSource narrator;
        Texture2D[] introSlides;
        const float IntroDuration = 50.5f;
        static readonly (string text, double start)[] Intro = {
            ("Когда-то рядом жили два королевства. Крысы и коты. У котов процветала магия, а крысы годами копили зависть.", 0),
            ("Однажды крысиные лазутчики пробрались во владения котов и выкрали древние свитки и сияющие кристаллы.", 7),
            ("Крысы исказили кошачью магию и влили её в своих воинов. Они стали бессмертными чудовищами, потеряв разум.", 13),
            ("Крысы начали войну. Магия котов не могла остановить чудовищ. Один за другим горели города.", 20.5),
            ("Совет Высших котов собрал последние силы и загнал чудовищ глубоко под землю вместе с запретной магией, запечатав проход руной.", 26),
            ("Столетиями хранители берегли печать. На очередном обходе они увидели, как она треснула. Камень под лапами рухнул, и весь отряд провалился под землю.", 34),
            ("Пролом остался слишком высоко. Оставаться на месте было опасно, и коты пошли в темноту искать другой выход.", 43),
        };
        public static bool BlocksInput => (instance && instance.active) || consumedFrame == Time.frameCount ||
            BarracksFinale.Playing(Expedition.I?.State);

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
            ReleaseBarracks();
            SceneManager.sceneLoaded -= Loaded;
            if (instance == this) instance = null;
        }
        void Loaded(Scene scene, LoadSceneMode _)
        {
            if (scene.name == "Intro") Run(PlayIntro());
        }
        void Update()
        {
            UpdateBarracks();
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
            Boot(); instance.Run(instance.PlayFinale(arrived));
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
            caption = introIncoming = -1;
            if (introMenu != null) introMenu.allowSceneActivation = true;
            introMenu = null;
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
        IEnumerator PlayIntro()
        {
            canSkip = true;
            tone = Color.black;
            if (introSlides == null)
            {
                introSlides = new Texture2D[Intro.Length];
                for (int i = 0; i < introSlides.Length; i++)
                    introSlides[i] = Resources.Load<Texture2D>($"MeowCinema/Intro{i + 1}");
            }
            if (!narrator)
            {
                narrator = gameObject.AddComponent<AudioSource>();
                narrator.playOnAwake = false;
                narrator.spatialBlend = 0;
                narrator.bypassReverbZones = true;
            }
            narrator.outputAudioMixerGroup = Soundscape.VoiceGroup;
            narrator.clip = Resources.Load<AudioClip>("MeowCinema/Voice/IntroNarration");
            if (!narrator.clip) Debug.LogWarning("Missing MeowDeep intro narration.", this);
            double start = IntroClock() + (narrator.clip ? .05 : 0);
            if (narrator.clip) narrator.PlayScheduled(start);
            while (!skip)
            {
                double elapsed = IntroClock() - start;
                if (elapsed >= IntroDuration) break;
                if (elapsed >= Intro[Intro.Length - 1].start && introMenu == null)
                {
                    introMenu = SceneManager.LoadSceneAsync("Menu");
                    introMenu.allowSceneActivation = false;
                }
                if (elapsed >= 0) PresentIntro(elapsed);
                yield return null;
            }
            narrator.Stop();
            caption = introIncoming = -1;
            veil = skip ? 0 : 1;
            canSkip = false;
            if (introMenu == null) introMenu = SceneManager.LoadSceneAsync("Menu");
            introMenu.allowSceneActivation = true;
            if (!introMenu.isDone) yield return introMenu;
            ResetView();
        }

        double IntroClock() => narrator.clip ? AudioSettings.dspTime : Time.realtimeSinceStartupAsDouble;

        void PresentIntro(double elapsed)
        {
            float menuAt = IntroDuration - Fade;
            if (elapsed >= menuAt)
            {
                caption = introIncoming = -1;
                introMenu.allowSceneActivation = true;
                veil = introMenu.isDone ? Mathf.Clamp01((float)((IntroDuration - elapsed) / Fade)) : 1;
                return;
            }

            caption = 0;
            introIncoming = -1;
            for (int i = 1; i < Intro.Length; i++)
            {
                double offset = elapsed - Intro[i].start;
                if (offset >= 0) caption = i;
                if (offset < -Cross / 2) break;
                if (offset < Cross / 2)
                {
                    introIncoming = i;
                    blend = Mathf.Clamp01((float)(offset / Cross + .5));
                    break;
                }
            }
            veil = Mathf.Max(Mathf.Clamp01(1 - (float)(elapsed / Fade)),
                Mathf.Clamp01(1 - (float)((menuAt - elapsed) / Fade)));
        }

        IEnumerator PlayFinale(Action arrived)
        {
            canSkip = true;
            tone = Color.white;
            var a = Resources.Load<Texture2D>("MeowCinema/Final1");
            var b = Resources.Load<Texture2D>("MeowCinema/Final2");
            // The squad reaches the lobby independently of each local presentation.
            var lobby = SceneManager.LoadSceneAsync("Lobby");
            if (lobby != null) lobby.completed += _ => arrived?.Invoke();
            yield return Animate(Fade,t=>veil=t,true);
            first = a;
            yield return Animate(Fade,t=>veil=1-t,true);
            yield return Animate(Slide,_=>{},true);
            if (!skip)
            {
                second = b;
                yield return Animate(Cross,t=>blend=t,true);
                first = second;
                second = null;
                blend = 0;
                yield return Animate(Slide,_=>{},true);
            }
            yield return Animate(Fade,t=>veil=t,true);
            first = second = null;
            if (lobby != null && !lobby.isDone) yield return lobby;
            if (!skip) yield return Animate(Fade,t=>veil=1-t,true);
            ResetView();
        }

        void OnGUI()
        {
            if (DrawBarracks() || !active) return;
            int oldDepth = GUI.depth; Color oldColor = GUI.color;
            GUI.depth = -9000;
            var rect = new Rect(0,0,Screen.width,Screen.height);
            if (first)
            {
                GUI.color = Color.white; GUI.DrawTexture(rect,first,ScaleMode.ScaleAndCrop);
                if (second && blend>0) { GUI.color = new Color(1,1,1,blend); GUI.DrawTexture(rect,second,ScaleMode.ScaleAndCrop); }
            }
            if (caption >= 0)
            {
                GUI.color = Color.white;
                int outgoing = introIncoming >= 0 ? introIncoming - 1 : caption;
                if (introSlides[outgoing]) GUI.DrawTexture(rect, introSlides[outgoing], ScaleMode.ScaleAndCrop);
                if (introIncoming >= 0 && introSlides[introIncoming])
                {
                    GUI.color = new Color(1, 1, 1, blend);
                    GUI.DrawTexture(rect, introSlides[introIncoming], ScaleMode.ScaleAndCrop);
                    GUI.color = Color.white;
                }

                subtitleStyle ??= new GUIStyle(GUI.skin.label)
                {
                    font = GameTypography.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true
                };
                subtitleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Mathf.Min(Screen.height / 30f, Screen.width / 45f)));
                subtitleStyle.normal.textColor = Color.white;
                string line = Intro[caption].text;
                float width = rect.width * .88f;
                float height = subtitleStyle.CalcHeight(new GUIContent(line), width);
                float pad = subtitleStyle.fontSize * .5f;
                var box = new Rect((rect.width - width) / 2, rect.height * .95f - height - pad, width, height);
                DrawIntroLabel(box, line, subtitleStyle);

                skipStyle ??= new GUIStyle(subtitleStyle) { alignment = TextAnchor.UpperRight, wordWrap = false };
                skipStyle.fontSize = Mathf.Max(12, subtitleStyle.fontSize * 3 / 4);
                var corner = new Rect(0, pad, rect.width - pad * 2, skipStyle.lineHeight + pad);
                DrawIntroLabel(corner, "Нажмите ESC, чтобы пропустить", skipStyle);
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

        static void DrawIntroLabel(Rect rect, string label, GUIStyle style)
        {
            float offset = Mathf.Max(1, style.fontSize * .075f);
            GUI.color = new Color(0, 0, 0, .95f);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), label, style);
            GUI.color = Color.white;
            GUI.Label(rect, label, style);
        }
    }
}
