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
        const float Fade = .48f, Cross = .75f;
        static ScreenCinema instance;
        static int consumedFrame = -1;
        Coroutine routine;
        MenuArrival arrival;
        bool active, skip, canSkip;
        float veil, blend;
        Color tone;
        GUIStyle subtitleStyle;
        GUIStyle skipStyle;
        int caption = -1;
        int incoming = -1;
        bool showingFinale;
        AsyncOperation introMenu;
        AudioSource narrator;
        Texture2D[] storySlides;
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
        const float FinaleDuration = 32f;
        static readonly (string text, double start)[] Ending = {
            ("Пять артефактов слились в один. Его силы хватило, чтобы открыть портал из глубин подземелья прямо на поверхность.", 0),
            ("Хранители шагнули в портал. Только на поверхности они увидели, что вдали открылись другие порталы. Из них выходили крысы и шли к городу.", 6.5),
            ("Тогда хранители поняли, что артефакт открыл выходы по всему подземелью. Они побежали в город предупредить жителей.", 14.5),
            ("Хранители понимали, что сами выпустили крыс. Теперь они взяли на себя защиту города. С артефактом, добытым в подземелье, они отправились к стенам, чтобы встретить крыс.", 21.5),
        };
        public static bool BlocksInput => (instance && instance.active) || consumedFrame == Time.frameCount ||
            FloorCutscene.Playing(Expedition.I?.State);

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
            ReleaseFloorFilm();
            FloorCutscenePause.Resume();
            SceneManager.sceneLoaded -= Loaded;
            if (instance == this) instance = null;
        }
        void Loaded(Scene scene, LoadSceneMode _)
        {
            if (scene.name == "Intro") Run(PlayIntro());
        }
        void Update()
        {
            UpdateFloorFilm();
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
            canSkip = true;
            yield return Animate(shot.Duration, t => veil = shot.Sample(t * shot.Duration), skippable: true);
            canSkip = false;
            veil = 1f;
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
            caption = incoming = -1;
            showingFinale = false;
            storySlides = null;
            if (introMenu != null) introMenu.allowSceneActivation = true;
            introMenu = null;
            if (narrator) narrator.Stop();
            veil = blend = 0;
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
            LoadStorySlides("Intro", Intro.Length);
            double start = StartNarration("IntroNarration");
            while (!skip)
            {
                double elapsed = NarrationClock() - start;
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
            caption = incoming = -1;
            veil = skip ? 0 : 1;
            canSkip = false;
            if (introMenu == null) introMenu = SceneManager.LoadSceneAsync("Menu");
            introMenu.allowSceneActivation = true;
            if (!introMenu.isDone) yield return introMenu;
            ResetView();
        }

        double StartNarration(string resource)
        {
            if (!narrator)
            {
                narrator = gameObject.AddComponent<AudioSource>();
                narrator.playOnAwake = false;
                narrator.spatialBlend = 0;
                narrator.bypassReverbZones = true;
            }
            narrator.outputAudioMixerGroup = Soundscape.VoiceGroup;
            narrator.clip = Resources.Load<AudioClip>("MeowCinema/Voice/" + resource);
            if (!narrator.clip) Debug.LogWarning($"Missing MeowDeep narration: {resource}.", this);
            double start = NarrationClock() + (narrator.clip ? .05 : 0);
            if (narrator.clip) narrator.PlayScheduled(start);
            return start;
        }

        double NarrationClock() => narrator.clip ? AudioSettings.dspTime : Time.realtimeSinceStartupAsDouble;

        void LoadStorySlides(string prefix, int count)
        {
            storySlides = new Texture2D[count];
            for (int i = 0; i < count; i++)
                storySlides[i] = Resources.Load<Texture2D>($"MeowCinema/{prefix}{i + 1}");
        }

        void PresentIntro(double elapsed)
        {
            float menuAt = IntroDuration - Fade;
            if (elapsed >= menuAt)
            {
                caption = incoming = -1;
                introMenu.allowSceneActivation = true;
                veil = introMenu.isDone ? Mathf.Clamp01((float)((IntroDuration - elapsed) / Fade)) : 1;
                return;
            }

            PresentCue(elapsed, Intro);
            veil = Mathf.Max(Mathf.Clamp01(1 - (float)(elapsed / Fade)),
                Mathf.Clamp01(1 - (float)((menuAt - elapsed) / Fade)));
        }

        void PresentCue(double elapsed, (string text, double start)[] cues)
        {
            caption = 0;
            incoming = -1;
            for (int i = 1; i < cues.Length; i++)
            {
                double offset = elapsed - cues[i].start;
                if (offset >= 0) caption = i;
                if (offset < -Cross / 2) break;
                if (offset < Cross / 2)
                {
                    incoming = i;
                    blend = Mathf.Clamp01((float)(offset / Cross + .5));
                    break;
                }
            }
        }

        IEnumerator PlayFinale(Action arrived)
        {
            canSkip = true;
            tone = Color.white;
            showingFinale = true;
            LoadStorySlides("Final", Ending.Length);
            // The squad reaches the lobby independently of each local presentation.
            var lobby = SceneManager.LoadSceneAsync("Lobby");
            if (lobby != null) lobby.completed += _ => arrived?.Invoke();
            yield return Animate(Fade,t=>veil=t,true);
            if (!skip)
            {
                double start = StartNarration("FinaleNarration");
                while (!skip)
                {
                    double elapsed = NarrationClock() - start;
                    if (elapsed >= FinaleDuration) break;
                    if (elapsed >= 0)
                    {
                        PresentCue(elapsed, Ending);
                        veil = Mathf.Clamp01(1 - (float)(elapsed / Fade));
                    }
                    yield return null;
                }
                narrator.Stop();
            }
            if (!skip) yield return Animate(Fade,t=>veil=t,true);
            caption = incoming = -1;
            if (lobby != null && !lobby.isDone) yield return lobby;
            if (!skip) yield return Animate(Fade,t=>veil=1-t,true);
            ResetView();
        }

        void OnGUI()
        {
            if (DrawFloorFilm()) return;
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
            if (caption >= 0)
            {
                DrawStorySlide(rect, incoming >= 0 ? incoming - 1 : caption, 1);
                if (incoming >= 0) DrawStorySlide(rect, incoming, blend);

                subtitleStyle ??= new GUIStyle(GUI.skin.label)
                {
                    font = GameTypography.Font, alignment = TextAnchor.MiddleCenter, wordWrap = true
                };
                subtitleStyle.fontSize = Mathf.Max(12, Mathf.RoundToInt(Mathf.Min(Screen.height / 30f, Screen.width / 45f)));
                subtitleStyle.normal.textColor = Color.white;
                string line = (showingFinale ? Ending : Intro)[caption].text;
                float width = rect.width * .88f;
                float height = subtitleStyle.CalcHeight(new GUIContent(line), width);
                float pad = subtitleStyle.fontSize * .5f;
                var box = new Rect((rect.width - width) / 2, rect.height * .95f - height - pad, width, height);
                DrawStoryLabel(box, line, subtitleStyle);

                if (showingFinale)
                {
                    skipStyle ??= new GUIStyle(subtitleStyle) { alignment = TextAnchor.UpperRight, wordWrap = false };
                    skipStyle.fontSize = Mathf.Max(12, subtitleStyle.fontSize * 3 / 4);
                    var corner = new Rect(0, pad, rect.width - pad * 2, skipStyle.lineHeight + pad);
                    DrawStoryLabel(corner, "Нажмите ESC, чтобы пропустить", skipStyle);
                }
            }
            if (veil > 0)
            {
                GUI.color = new Color(tone.r,tone.g,tone.b,veil);
                GUI.DrawTexture(rect,Texture2D.whiteTexture);
            }
            GUI.color = oldColor; GUI.depth = oldDepth;
        }

        void DrawStorySlide(Rect rect, int index, float opacity)
        {
            GUI.color = new Color(1, 1, 1, opacity);
            if (storySlides[index]) GUI.DrawTexture(rect, storySlides[index], ScaleMode.ScaleAndCrop);
        }

        static void DrawStoryLabel(Rect rect, string label, GUIStyle style)
        {
            float offset = Mathf.Max(1, style.fontSize * .075f);
            GUI.color = new Color(0, 0, 0, .95f);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), label, style);
            GUI.color = Color.white;
            GUI.Label(rect, label, style);
        }
    }
}
