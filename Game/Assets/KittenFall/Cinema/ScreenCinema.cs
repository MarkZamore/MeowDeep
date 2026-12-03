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
            yield return Animate(MenuArrival.Duration, t => veil = shot.Sample(t * MenuArrival.Duration));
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
        IEnumerator Sequence(bool finale, Action arrived)
        {
            canSkip = true;
            tone = finale ? Color.white : Color.black;
            string story = finale ? "Final" : "Intro";
            var slides = new Texture2D[finale ? 2 : 9];
            for (int i = 0; i < slides.Length; i++)
                slides[i] = Resources.Load<Texture2D>($"MeowCinema/{story}{i + 1}");
            AsyncOperation lobby = null;
            if (finale)
            {
                // The squad reaches the lobby independently of each local presentation.
                lobby = SceneManager.LoadSceneAsync("Lobby");
                if (lobby != null) lobby.completed += _ => arrived?.Invoke();
                yield return Animate(Fade,t=>veil=t,true);
            }
            first = slides[0];
            yield return Animate(Fade,t=>veil=1-t,true);
            yield return Animate(Slide,_=>{},true);
            for (int i = 1; i < slides.Length && !skip; i++)
            {
                second = slides[i];
                yield return Animate(Cross,t=>blend=t,true);
                first = second;
                second = null;
                blend = 0;
                yield return Animate(Slide,_=>{},true);
            }
            yield return Animate(Fade,t=>veil=t,true);
            first = second = null;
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
