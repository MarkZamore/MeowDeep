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
        float veil, blend;
        Color tone;
        Texture2D first, second;
        GUIStyle subtitleStyle;
        GUIStyle skipStyle;
        int caption = -1;
        int introIncoming = -1;
        AsyncOperation introMenu;
        AudioSource narrator;
        GUIStyle slideNumberStyle;
        const int IntroDuration = 58;
        static readonly (string text, int start)[] Intro = {
            ("Когда-то рядом жили два королевства. Крысы и коты. У котов процветала магия, а крысы годами копили зависть.", 0),
            ("Однажды крысиные лазутчики пробрались во владения котов и выкрали древние свитки и сияющие кристаллы.", 7),
            ("Крысы исказили кошачью магию и влили её в своих воинов. Они стали бессмертными чудовищами, потеряв разум.", 14),
            ("Началась война. Магия котов не могла остановить чудовищ. Один за другим горели города.", 22),
            ("Совет Высших котов собрал последние силы и загнал чудовищ глубоко под землю вместе с запретной магией, запечатав проход руной.", 29),
            ("Столетиями хранители берегли печать. На очередном обходе они увидели, как она треснула. Камень под лапами рухнул, и весь отряд провалился под землю.", 39),
            ("Пролом остался слишком высоко. Оставаться на месте было опасно, и коты пошли в темноту искать другой выход.", 50),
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
            if (scene.name == "Intro") Run(PlayIntro());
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
            first = second = null; veil = blend = 0;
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
        // Shortest ride of the lift in the dark, so its sound reads as a descent even when the floor loads fast.
        const float LiftRide = 2.8f;
        // The floor card shown after arrival: fade in, hold, fade out.
        const float CardIn = .6f, CardHold = 2.6f, CardOut = .9f;
        // Longest wait in the dark for the host to place the squad on the new floor.
        const float ArrivalWait = 10f;

        static int FloorOf(string scene) =>
            scene != null && scene.StartsWith("Floor") && int.TryParse(scene.Substring(5), out int n) && n is >= 1 and <= 5 ? n : 0;

        IEnumerator CrossFloor(string destination, Action arrived)
        {
            tone = Color.black;
            int floor = FloorOf(destination);
            var from = WorldMap.Current;
            // Floors 1-4 are left in the lift: the screen goes dark and the car rides down while the next floor loads.
            bool lift = from && from.floor is >= 1 and <= 4 && floor == from.floor + 1;
            if (from && from.floor == 0 && from.lobbyDoor)
            {
                var door = from.lobbyDoor;
                var closed = door.localRotation;
                yield return Animate(.48f, t =>
                {
                    if (door) door.localRotation = closed * Quaternion.Euler(0, 85f * Mathf.SmoothStep(0, 1, t), 0);
                });
            }
            float departed = Time.unscaledTime;
            if (lift) Soundscape.LiftDeparts();
            yield return Animate(lift ? 1f : .7f, t => veil = t);
            yield return new WaitForSecondsRealtime(.22f);
            yield return SceneManager.LoadSceneAsync(destination);
            arrived?.Invoke();
            // Stay dark until the host has placed the squad, so nobody sees the cats jump to their places.
            float loaded = Time.unscaledTime;
            while (Time.unscaledTime - loaded < ArrivalWait &&
                   (!ActorStage.PlayerCamera || Expedition.I && Expedition.I.State.transitioning)) yield return null;
            if (lift)
            {
                while (Time.unscaledTime - departed < LiftRide) yield return null;
                Soundscape.LiftArrives();
                yield return new WaitForSecondsRealtime(.55f);
            }
            else yield return new WaitForSecondsRealtime(.22f);
            if (floor > 0) ShowFloorCard(floor);
            yield return Animate(.7f, t => veil = 1 - t);
            ResetView();
        }

        // "Этаж N" and the floor's name over the game after arrival. It does not block input.
        int cardFloor;
        float cardShown = float.NegativeInfinity;
        GUIStyle cardNumber, cardName;

        void ShowFloorCard(int floor)
        {
            cardFloor = floor;
            cardShown = Time.unscaledTime;
        }

        internal static string FloorCard => instance && instance.CardAlpha() > 0 ? $"Этаж {instance.cardFloor}" : "";

        float CardAlpha()
        {
            float age = Time.unscaledTime - cardShown;
            if (cardFloor <= 0 || age < 0 || age > CardIn + CardHold + CardOut) return 0;
            if (age < CardIn) return Mathf.SmoothStep(0, 1, age / CardIn);
            if (age < CardIn + CardHold) return 1;
            return Mathf.SmoothStep(1, 0, (age - CardIn - CardHold) / CardOut);
        }

        void DrawFloorCard()
        {
            float alpha = CardAlpha();
            if (alpha <= 0) return;
            var scene = SceneManager.GetActiveScene().name;
            if (FloorOf(scene) != cardFloor) { cardFloor = 0; return; }
            cardNumber ??= new GUIStyle(GUI.skin.label)
                { font = GameTypography.Font, alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold };
            cardName ??= new GUIStyle(GUI.skin.label) { font = GameTypography.Font, alignment = TextAnchor.UpperCenter };
            cardNumber.fontSize = Mathf.Clamp(Screen.height / 11, 28, 128);
            cardName.fontSize = Mathf.Clamp(Screen.height / 24, 16, 60);
            float middle = Screen.height * .3f;
            var number = new Rect(0, middle - cardNumber.fontSize * 1.4f, Screen.width, cardNumber.fontSize * 1.4f);
            var name = new Rect(0, middle + cardName.fontSize * .3f, Screen.width, cardName.fontSize * 1.6f);
            string label = $"Этаж {cardFloor}", place = GameIdentity.Floors[cardFloor];
            float lift = (1 - alpha) * 10f;
            number.y += lift;
            name.y += lift;
            Shadowed(number, label, cardNumber, new Color(.96f, .91f, .8f, alpha), alpha);
            Shadowed(name, place, cardName, new Color(.86f, .78f, .62f, alpha), alpha);
            float width = Mathf.Min(Screen.width * .32f, cardNumber.fontSize * 5f);
            GUI.color = new Color(.86f, .7f, .45f, alpha * .85f);
            GUI.DrawTexture(new Rect((Screen.width - width) / 2, middle + cardName.fontSize * .1f, width, 2f), Texture2D.whiteTexture);
        }

        static void Shadowed(Rect rect, string text, GUIStyle style, Color color, float alpha)
        {
            style.normal.textColor = new Color(0, 0, 0, alpha * .75f);
            float offset = Mathf.Max(2f, style.fontSize * .04f);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), text, style);
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
        }
        IEnumerator PlayIntro()
        {
            canSkip = true;
            tone = Color.black;
            if (!narrator)
            {
                narrator = gameObject.AddComponent<AudioSource>();
                narrator.playOnAwake = false;
                narrator.spatialBlend = 0;
                narrator.bypassReverbZones = true;
            }
            narrator.outputAudioMixerGroup = Soundscape.VoiceGroup;
            narrator.clip = Resources.Load<AudioClip>("MeowCinema/Voice/Intro58");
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
            if (!active)
            {
                if (cardFloor > 0)
                {
                    int depth = GUI.depth; Color color = GUI.color;
                    GUI.depth = -8000;
                    DrawFloorCard();
                    GUI.color = color; GUI.depth = depth;
                }
                return;
            }
            int oldDepth = GUI.depth; Color oldColor = GUI.color;
            GUI.depth = -9000;
            DrawFloorCard();
            var rect = new Rect(0,0,Screen.width,Screen.height);
            if (first)
            {
                GUI.color = Color.white; GUI.DrawTexture(rect,first,ScaleMode.ScaleAndCrop);
                if (second && blend>0) { GUI.color = new Color(1,1,1,blend); GUI.DrawTexture(rect,second,ScaleMode.ScaleAndCrop); }
            }
            if (caption >= 0)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                slideNumberStyle ??= new GUIStyle(GUI.skin.label)
                {
                    font = GameTypography.Font, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold
                };
                slideNumberStyle.fontSize = Mathf.Clamp(Screen.width / 21, 20, 96);
                slideNumberStyle.normal.textColor = Color.black;
                int outgoing = introIncoming >= 0 ? introIncoming - 1 : caption;
                GUI.Label(rect, $"Слайд №{outgoing + 1}", slideNumberStyle);
                if (introIncoming >= 0)
                {
                    GUI.color = new Color(1, 1, 1, blend);
                    GUI.DrawTexture(rect, Texture2D.whiteTexture);
                    GUI.Label(rect, $"Слайд №{introIncoming + 1}", slideNumberStyle);
                    GUI.color = Color.white;
                }

                subtitleStyle ??= new GUIStyle(GUI.skin.label)
                {
                    font = GameTypography.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true
                };
                subtitleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Mathf.Min(Screen.height / 30f, Screen.width / 45f)));
                subtitleStyle.normal.textColor = Color.black;
                string line = Intro[caption].text;
                float width = rect.width * .88f;
                float height = subtitleStyle.CalcHeight(new GUIContent(line), width);
                float pad = subtitleStyle.fontSize * .5f;
                var box = new Rect((rect.width - width) / 2, rect.height * .95f - height - pad, width, height);
                GUI.Label(box, line, subtitleStyle);

                skipStyle ??= new GUIStyle(subtitleStyle) { alignment = TextAnchor.UpperRight, wordWrap = false };
                skipStyle.fontSize = Mathf.Max(12, subtitleStyle.fontSize * 3 / 4);
                var corner = new Rect(0, pad, rect.width - pad * 2, skipStyle.lineHeight + pad);
                GUI.Label(corner, "Нажмите ESC, чтобы пропустить", skipStyle);
            }
            if (veil > 0)
            {
                GUI.color = new Color(tone.r,tone.g,tone.b,veil);
                GUI.DrawTexture(rect,Texture2D.whiteTexture);
            }
            GUI.color = oldColor; GUI.depth = oldDepth;
        }
    }
}
