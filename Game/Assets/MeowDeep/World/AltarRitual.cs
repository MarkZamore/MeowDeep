using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // The altar ritual of the fifth floor as every player sees it. The floor authoring puts this object on the top of
    // the central pedestal of the altar (Editor/AltarAssets.cs). Once the five artifacts sit in the altar they rise
    // and turn (WorldDisplay asks Floating), beams of light climb from the central pedestal, threads of light join the
    // artifacts to it and the walls of the hall show how to begin: a microphone or a chat bubble and the start word.
    // During the ritual the word to name hangs over the pedestal, turned to the viewer, with three marks under it
    // for the words named in a row. Each player reads the words in the language of their voice commands. A wrong word
    // turns red and shakes before the next word appears.
    // The practice altar of the speech test room (Editor/VoiceRoomAuthor.cs) carries its own five artifacts in seats.
    // Everything here follows WorldState; the host judges the words in RitualRules.
    [DefaultExecutionOrder(200)]
    public sealed class AltarRitual : MonoBehaviour
    {
        [Tooltip("The last artifact rests this high above the pedestal top.")]
        public float artifactLift = .3f;
        [Tooltip("The word of the ritual hangs this high above the pedestal top.")]
        public float wordHeight = 1.2f;
        [Tooltip("Height of the hall floor below the pedestal top.")]
        public float floorBelow = 1.27f;
        [Tooltip("Height of the centre of the wall hints above the hall floor.")]
        public float hintHeight = 1.9f;
        [Tooltip("Practice altar only: the artifacts in its sockets, each with its pivot at the foot of the artifact.")]
        public Transform[] seats = System.Array.Empty<Transform>();

        public Vector3 ArtifactSpot => transform.position + Vector3.up * artifactLift;

        // The last artifact rests high on the central pedestal: the navigation trail looks for a place to stand at
        // the foot of the pedestal, this far below the artifact. Any other point lies at the height of a dropped item.
        internal static float Lift(Vector3 point) =>
            Current && (point - Current.ArtifactSpot).sqrMagnitude < .01f ? Current.artifactLift + Current.floorBelow : TrailGoal.ItemLift;
        public static AltarRitual Current { get; private set; }
        // Wall hints placed in this scene, for tests.
        public IReadOnlyList<Transform> Hints => hints;

        static readonly Color Gold = new Color(1f, .78f, .42f), Pale = new Color(.75f, .9f, 1f), Wrong = new Color(1f, .28f, .2f);
        const float Rise = .3f, RiseTime = 2.2f, TurnSpeed = 50f;
        const float WordAppear = .45f, WordLeave = .7f, NextWordDelay = .35f;
        // A wrong word stays red for MissHold seconds, is gone after MissLeave, and then the next word appears.
        const float MissHold = .55f, MissLeave = .9f;
        // The practice altar brings its artifacts back this long after the ritual, ready to begin again.
        const float PracticeReturn = 2.5f;
        // After the ritual the five artifacts fly into the hub over the central pedestal; the light goes out once
        // the last artifact has been taken from it.
        const float MergeTime = 1.1f, DimTime = 1.6f, HubHeight = .55f;

        static Mesh quad;
        static Texture2D microphone, bubble, halo;

        readonly List<Transform> hints = new List<Transform>();
        readonly List<TextMesh> hintTexts = new List<TextMesh>();
        // Under the microphone the radio key, under the chat bubble the key that opens the chat.
        readonly List<(TextMesh radio, TextMesh chat)> hintKeys = new List<(TextMesh, TextMesh)>();
        readonly List<(Material microphone, Material chat, Material backing)> hintGlyphs =
            new List<(Material, Material, Material)>();
        readonly List<Material> owned = new List<Material>();
        Transform column, rays, wordRoot;
        Material columnMaterial, rayMaterial, threadMaterial, haloMaterial;
        readonly Transform[] threads = new Transform[5];
        Vector3[] seatFeet = System.Array.Empty<Vector3>(), seatScales = System.Array.Empty<Vector3>();
        Quaternion[] seatTurns = System.Array.Empty<Quaternion>();
        readonly Material[] markMaterials = new Material[RitualRules.Needed];
        readonly Transform[] marks = new Transform[RitualRules.Needed];
        Light glow;
        float ceiling = 2.4f;

        sealed class Word
        {
            public Transform root;
            public TextMesh text;
            public int word = -1;
            public float born, left = -1;
            public bool missed;
        }
        Word shown, leaving;

        float awakeAt, flash, flashTime = -10, missTime = -10, doneTime = -10, lit;
        bool primed, woken;
        int lastStage, lastPulse, lastMisses;
        string language, radioBinding;
        int radioMode = -1;
        static readonly int RadioAction = System.Array.IndexOf(CrewControls.Actions, "radio");

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        void OnDestroy()
        {
            foreach (var material in owned)
                if (material) Destroy(material);
        }

        void Start()
        {
            if (!quad) quad = BuildQuad();
            seatFeet = new Vector3[seats.Length];
            seatScales = new Vector3[seats.Length];
            seatTurns = new Quaternion[seats.Length];
            for (int i = 0; i < seats.Length; i++)
                if (seats[i]) (seatFeet[i], seatTurns[i], seatScales[i]) = (seats[i].position, seats[i].rotation, seats[i].localScale);
            if (Physics.Raycast(transform.position + Vector3.up * .3f, Vector3.up, out var roof, 6f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                ceiling = Mathf.Clamp(roof.distance + .3f, 1.4f, 4f);
            BuildBeams();
            BuildWord();
            PlaceHints();
            glow = new GameObject("Altar glow").AddComponent<Light>();
            glow.transform.SetParent(transform, false);
            glow.transform.localPosition = Vector3.up * .75f;
            glow.type = LightType.Point;
            glow.range = 7.5f;
            glow.color = Gold;
            glow.shadows = LightShadows.None;
            glow.enabled = false;
            SetVisible(0, 0);
        }

        // The seated artifact i floats up and turns about its own vertical axis once the altar is awake.
        public static bool Floating(WorldState state, int index, out float lift, out float turn)
        {
            lift = turn = 0;
            var altar = Current;
            if (!altar || !altar.woken || !RitualRules.Awake(state)) return false;
            float t = Time.time - altar.awakeAt;
            float rise = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / RiseTime));
            lift = rise * (Rise + .035f * Mathf.Sin(Time.time * 1.7f + index * 1.3f));
            // The spin speeds up over the rise: the angle is the integral of a linear ramp, then of a constant.
            turn = TurnSpeed * (t < RiseTime ? t * t / (2 * RiseTime) : t - RiseTime / 2) + index * 72f;
            return true;
        }

        // After the ritual the five artifacts leave their sockets for the last artifact: 0 while they sit in the
        // sockets, 1 once they have merged into it. A player who arrives later finds them gone.
        public static float Merged(WorldState state)
        {
            if (state == null || state.ritual != RitualRules.Done) return 0;
            var altar = Current;
            return altar ? Mathf.Clamp01((Time.time - altar.doneTime) / MergeTime) : 1;
        }

        // Where the threads of light meet and the merging artifacts go.
        public static Vector3 Hub => Current ? Current.transform.position + Vector3.up * HubHeight : Vector3.zero;

        // The last artifact still rests on the central pedestal where the ritual left it.
        bool KeyRests(WorldState state)
        {
            var key = state.items == null ? null : System.Array.Find(state.items, item => item != null && item.id == 6);
            return key != null && key.active && string.IsNullOrEmpty(key.owner) && !key.loose &&
                (key.position - ArtifactSpot).sqrMagnitude < .04f;
        }

        void LateUpdate()
        {
            var session = Expedition.I;
            if (!session || session.State.scene != gameObject.scene.name)
            {
                SetVisible(0, 0);
                return;
            }
            var state = session.State;
            float now = Time.time;
            bool awake = RitualRules.Awake(state);
            if (LabelsStale()) Relabel();
            Observe(state, awake, now);

            bool practice = RitualRules.Practice(state);
            float rise = awake ? Mathf.Clamp01((now - awakeAt) / RiseTime) : 0;
            // The hints show while the altar waits for the start word; the practice altar waits for it again.
            bool waiting = state.ritual == RitualRules.Idle || practice && state.ritual == RitualRules.Done;
            float hintsFrom = state.ritual == RitualRules.Idle ? awakeAt + 1f : doneTime + PracticeReturn;
            float hintsShown = awake && waiting ? Mathf.Clamp01((now - hintsFrom) / 1.5f) : 0;
            float beams = rise * (state.ritual switch
            {
                RitualRules.Chanting => .7f + .12f * state.ritualCount,
                RitualRules.Done => .55f,
                _ => .55f,
            });
            flash = Mathf.Max(0, 1 - (now - flashTime) / .6f);
            float miss = Mathf.Max(0, 1 - (now - missTime) / .8f);
            float done = Mathf.Max(0, 1 - (now - doneTime) / 2.2f);
            // The altar shines while it is awake, and after the ritual until the last artifact is taken away.
            bool shining = awake && (state.ritual != RitualRules.Done || KeyRests(state) || practice);
            lit = shining ? 1 : Mathf.MoveTowards(lit, 0, Time.deltaTime / DimTime);
            beams = (beams * (1 - .45f * miss) + .7f * flash + 1.6f * done) * lit;
            SetVisible(beams, hintsShown);
            if (practice) PoseSeats(state, now);
            if (beams <= 0) return;

            var tint = Color.Lerp(Gold, Wrong, miss * .8f);
            columnMaterial.color = Alpha(tint, Mathf.Min(1, .32f * beams));
            rayMaterial.color = Alpha(Color.Lerp(tint, Pale, .25f), Mathf.Min(1, .3f * beams));
            threadMaterial.color = Alpha(Color.Lerp(Pale, tint, .4f), Mathf.Min(1, .5f * beams));
            rays.localRotation = Quaternion.Euler(0, now * 18f, 0);
            glow.intensity = (1.2f + .25f * Mathf.Sin(now * 2.3f)) * beams;
            glow.color = tint;
            PlaceThreads(state, now);
            AnimateWords(state, now);
        }

        // Turns the changes of the shared state into animations and sounds. The first look only takes the state over,
        // so a player who arrives late sees it as it is.
        void Observe(WorldState state, bool awake, float now)
        {
            if (!awake) woken = false;
            else if (!woken)
            {
                woken = true;
                awakeAt = primed ? now : now - 10f;
                if (primed) Soundscape.Ritual("wake", transform.position);
            }
            bool changed = state.ritualPulse != lastPulse || state.ritual != lastStage;
            if (primed && changed && awake)
            {
                bool missed = state.ritualMisses != lastMisses;
                if (state.ritual == RitualRules.Chanting && lastStage != RitualRules.Chanting)
                {
                    Present(state.ritualWord, now);
                    Soundscape.Ritual("word", transform.position);
                }
                else if (state.ritual == RitualRules.Chanting)
                {
                    // After a mistake the next word waits for the red one to go.
                    Leave(missed, now);
                    Present(state.ritualWord, now + (missed ? MissLeave : NextWordDelay));
                    if (missed) { missTime = now; Soundscape.Ritual("miss", transform.position); }
                    else { flashTime = now; Soundscape.Ritual("word", transform.position); }
                }
                else if (state.ritual == RitualRules.Done)
                {
                    Leave(false, now);
                    doneTime = flashTime = now;
                    Soundscape.Ritual("done", transform.position);
                }
            }
            else if (!primed || !awake)
            {
                if (state.ritual == RitualRules.Chanting) Present(state.ritualWord, now - 1f);
                else Hide();
            }
            if (state.ritual == RitualRules.Idle && lastStage != RitualRules.Idle) Hide();
            lastStage = state.ritual;
            lastPulse = state.ritualPulse;
            lastMisses = state.ritualMisses;
            primed = true;
        }

        void Present(int word, float at)
        {
            shown.word = word;
            shown.born = at;
            shown.left = -1;
            shown.missed = false;
            shown.text.text = VoiceLexicon.RitualCaption(word, GameSettings.Language);
        }

        // The word on show leaves: it flies up in gold, or turns red and shakes after a mistake.
        void Leave(bool missed, float now)
        {
            if (shown.word < 0) return;
            (shown, leaving) = (leaving, shown);
            leaving.left = now;
            leaving.missed = missed;
            shown.word = -1;
            shown.left = -1;
        }

        void Hide()
        {
            shown.word = leaving.word = -1;
            shown.left = leaving.left = -1;
        }

        void AnimateWords(WorldState state, float now)
        {
            var eye = ActorStage.PlayerCamera ? ActorStage.PlayerCamera.transform : Camera.main ? Camera.main.transform : null;
            if (eye)
            {
                var facing = Vector3.ProjectOnPlane(wordRoot.position - eye.position, Vector3.up);
                if (facing.sqrMagnitude > .0001f) wordRoot.rotation = Quaternion.LookRotation(facing);
            }
            float bob = .03f * Mathf.Sin(now * 1.4f);
            bool chanting = state.ritual == RitualRules.Chanting;
            bool afterglow = state.ritual == RitualRules.Done && now - doneTime < 1.6f;
            Pose(shown, now, bob);
            Pose(leaving, now, bob);
            float marksShown = chanting ? 1 : afterglow ? 1 - Mathf.Clamp01((now - doneTime - .8f) / .8f) : 0;
            float miss = Mathf.Max(0, 1 - (now - missTime) / .6f);
            for (int i = 0; i < marks.Length; i++)
            {
                bool lit = i < state.ritualCount;
                float size = lit ? .26f : .17f;
                marks[i].gameObject.SetActive(marksShown > 0);
                marks[i].localPosition = new Vector3((i - 1) * .27f, -.3f + bob - size * .5f, -.01f);
                marks[i].localScale = new Vector3(size, size, 1);
                var color = lit ? Gold : Color.Lerp(Pale, Wrong, miss);
                markMaterials[i].color = Alpha(color, marksShown * (lit ? 1f : .45f + .5f * miss));
            }
            haloMaterial.color = Alpha(Color.Lerp(Gold, Wrong, miss), (chanting ? .22f : 0) + .4f * flash);
        }

        void Pose(Word slot, float now, float bob)
        {
            // A word that has left is gone once its animation ends.
            bool alive = slot.left >= 0 ? now - slot.left < (slot.missed ? MissLeave : WordLeave) : slot.word >= 0 && now >= slot.born;
            slot.root.gameObject.SetActive(alive);
            if (!alive) return;
            if (slot.left >= 0)
            {
                float t = Mathf.Clamp01((now - slot.left) / WordLeave);
                float fade = 1 - t;
                if (slot.missed)
                {
                    // Red at once with a jolt, shaking while it holds, then it sinks and fades.
                    float age = now - slot.left;
                    float sink = Mathf.Clamp01((age - MissHold) / (MissLeave - MissHold));
                    float shake = Mathf.Sin(age * 48f) * .075f * (1 - Mathf.Clamp01(age / MissHold) * .6f) * (1 - sink);
                    slot.root.localPosition = new Vector3(shake, bob - .12f * sink * sink, 0);
                    slot.root.localScale = Vector3.one * (1 + .14f * Mathf.Max(0, 1 - age * 6f) - .12f * sink);
                    slot.text.color = Alpha(Color.Lerp(Wrong, new Color(1f, .5f, .4f), .35f * Mathf.Max(0, 1 - age * 4f)), 1 - sink);
                }
                else
                {
                    slot.root.localPosition = new Vector3(0, bob + .5f * t, 0);
                    slot.root.localScale = Vector3.one * (1 + .4f * t);
                    slot.text.color = Alpha(Color.Lerp(Color.white, Gold, Mathf.Clamp01(t * 3)), fade);
                }
                return;
            }
            float a = Mathf.Clamp01((now - slot.born) / WordAppear);
            // A little overshoot, then the word settles and breathes.
            float grow = 1 + 2.2f * Mathf.Pow(a - 1, 3) + 1.2f * Mathf.Pow(a - 1, 2);
            slot.root.localPosition = new Vector3(0, bob - .15f * (1 - a), 0);
            slot.root.localScale = Vector3.one * Mathf.Max(.01f, grow) * (1 + .025f * Mathf.Sin(now * 3.1f));
            slot.text.color = Alpha(Color.Lerp(Gold, Color.white, .55f + .2f * Mathf.Sin(now * 2.2f)), a);
        }

        void PlaceThreads(WorldState state, float now)
        {
            var hub = transform.position + Vector3.up * HubHeight;
            bool practice = RitualRules.Practice(state);
            for (int i = 0; i < threads.Length; i++)
            {
                Vector3 foot;
                bool seated;
                // The threads go when the artifacts leave their sockets for the last artifact.
                if (practice)
                {
                    seated = i < seats.Length && seats[i] && Returned(state, now) >= 1;
                    foot = seated ? seatFeet[i] : Vector3.zero;
                }
                else
                {
                    var relic = i < state.items.Length ? System.Array.Find(state.items, item => item.id == i + 1) : null;
                    seated = relic != null && !relic.active && (state.fusedParts & (1 << i)) != 0 &&
                        state.ritual != RitualRules.Done;
                    foot = seated ? relic.position : Vector3.zero;
                }
                threads[i].gameObject.SetActive(seated);
                if (!seated) continue;
                Floating(state, i, out float lift, out _);
                var from = foot + Vector3.up * (lift + .14f);
                var span = hub - from;
                threads[i].position = from;
                threads[i].rotation = Quaternion.FromToRotation(Vector3.up, span);
                threads[i].localScale = new Vector3(1, span.magnitude, 1);
            }
        }

        // The practice altar's own artifacts float and turn like seated ones, merge into the hub when the ritual is
        // done, and come back to their sockets a little later.
        void PoseSeats(WorldState state, float now)
        {
            float merged = Merged(state), back = Returned(state, now);
            for (int i = 0; i < seats.Length; i++)
            {
                if (!seats[i]) continue;
                Floating(state, i, out float lift, out float turn);
                float size = back > 0 ? Mathf.SmoothStep(0, 1, back) : 1 - merged * merged;
                seats[i].gameObject.SetActive(size > .01f);
                var rest = seatFeet[i] + Vector3.up * lift;
                var foot = back > 0 ? rest : Vector3.Lerp(rest, Hub, Mathf.SmoothStep(0, 1, merged));
                seats[i].SetPositionAndRotation(foot, Quaternion.Euler(0, turn, 0) * seatTurns[i]);
                seats[i].localScale = seatScales[i] * Mathf.Max(.01f, size);
            }
        }

        // 1 while the practice artifacts sit in their sockets, rising from 0 as they come back after the ritual.
        float Returned(WorldState state, float now) =>
            state.ritual == RitualRules.Done ? Mathf.Clamp01((now - doneTime - PracticeReturn) / .6f) : 1;

        void SetVisible(float beams, float hintsShown)
        {
            bool on = beams > 0;
            if (column) column.gameObject.SetActive(on);
            if (rays) rays.gameObject.SetActive(on);
            if (glow) glow.enabled = on;
            if (wordRoot) wordRoot.gameObject.SetActive(on);
            if (!on && threads[0])
                foreach (var thread in threads) thread.gameObject.SetActive(false);
            for (int i = 0; i < hints.Count; i++)
            {
                hints[i].gameObject.SetActive(hintsShown > 0);
                if (hintsShown <= 0) continue;
                float breath = .85f + .15f * Mathf.Sin(Time.time * 1.6f + i);
                var (microphone, chat, backing) = hintGlyphs[i];
                microphone.color = chat.color = Alpha(Pale, .8f * hintsShown * breath);
                backing.color = Alpha(Gold, .14f * hintsShown);
            }
            for (int i = 0; i < hintTexts.Count; i++)
                hintTexts[i].color = Alpha(hintTexts[i].color, hintsShown * (i % 3 == 1 ? 1f : .8f));
            foreach (var (radio, chat) in hintKeys)
            {
                radio.color = Alpha(radio.color, hintsShown * .9f);
                chat.color = Alpha(chat.color, hintsShown * .9f);
            }
        }

        // Light ---------------------------------------------------------------------------------------------------

        void BuildBeams()
        {
            columnMaterial = Glow(null, true, .5f);
            rayMaterial = Glow(null, true, .9f);
            threadMaterial = Glow(null, true, 1.4f);
            column = new GameObject("Light column").transform;
            column.SetParent(transform, false);
            Crossed(column, columnMaterial, .85f, ceiling, 3);
            rays = new GameObject("Light rays").transform;
            rays.SetParent(transform, false);
            for (int i = 0; i < 6; i++)
            {
                var ray = new GameObject("Ray " + (i + 1)).transform;
                ray.SetParent(rays, false);
                ray.localPosition = Vector3.up * .05f;
                ray.localRotation = Quaternion.Euler(0, i * 60f, 0) * Quaternion.Euler(24f + 8f * (i % 2), 0, 0);
                Crossed(ray, rayMaterial, .13f, Mathf.Min(2.4f, ceiling), 2);
            }
            for (int i = 0; i < threads.Length; i++)
            {
                threads[i] = new GameObject("Thread " + (i + 1)).transform;
                threads[i].SetParent(transform, true);
                Crossed(threads[i], threadMaterial, .07f, 1f, 2);
            }
        }

        // Quads that cross along the local up axis, each width wide and length long, so a beam looks round.
        static void Crossed(Transform parent, Material material, float width, float length, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var face = new GameObject("Face", typeof(MeshFilter), typeof(MeshRenderer));
                face.transform.SetParent(parent, false);
                face.transform.localRotation = Quaternion.Euler(0, i * 180f / count, 0);
                face.transform.localScale = new Vector3(width, length, 1);
                face.GetComponent<MeshFilter>().sharedMesh = quad;
                var renderer = face.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        // The word -----------------------------------------------------------------------------------------------

        void BuildWord()
        {
            wordRoot = new GameObject("Ritual word").transform;
            wordRoot.SetParent(transform, false);
            wordRoot.localPosition = Vector3.up * wordHeight;
            haloMaterial = Glow(Halo, false, 0);
            var back = Sprite("Halo", wordRoot, haloMaterial, new Vector3(0, -.02f, .05f), new Vector2(2.2f, .9f));
            back.localRotation = Quaternion.identity;
            shown = NewWord("Word A");
            leaving = NewWord("Word B");
            for (int i = 0; i < marks.Length; i++)
            {
                markMaterials[i] = Glow(Halo, false, 0);
                marks[i] = Sprite("Mark " + (i + 1), wordRoot, markMaterials[i], Vector3.zero, Vector2.one);
            }
        }

        Word NewWord(string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(wordRoot, false);
            var text = Label(root, "Text", Vector3.zero, "", .34f, Color.white);
            root.gameObject.SetActive(false);
            return new Word { root = root, text = text };
        }

        // Wall hints ---------------------------------------------------------------------------------------------

        // Up to four flat stretches of wall round the hall, at least 70 degrees apart as seen from the altar.
        void PlaceHints()
        {
            var centre = transform.position;
            var origin = new Vector3(centre.x, centre.y - floorBelow + hintHeight, centre.z);
            var found = new List<(float yaw, RaycastHit hit)>();
            for (int i = 0; i < 24; i++)
            {
                float yaw = i * 15f;
                var direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                if (Physics.Raycast(origin, direction, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    hit.distance > 3f && Flat(origin, hit)) found.Add((yaw, hit));
            }
            // Walls facing the altar squarely first.
            found.Sort((a, b) => Vector3.Dot(b.hit.normal, (origin - b.hit.point).normalized)
                .CompareTo(Vector3.Dot(a.hit.normal, (origin - a.hit.point).normalized)));
            var chosen = new List<float>();
            foreach (var (yaw, hit) in found)
            {
                if (chosen.Count == 4 || chosen.Exists(other => Mathf.Abs(Mathf.DeltaAngle(other, yaw)) < 70f)) continue;
                chosen.Add(yaw);
                Hint(hit);
            }
        }

        // The panel needs a plain wall: no door, prop or turn of the wall under any of its corners.
        static bool Flat(Vector3 origin, RaycastHit hit)
        {
            var normal = hit.normal;
            if (Mathf.Abs(normal.y) > .2f || Vector3.Dot(normal, (origin - hit.point).normalized) < .6f || Moving(hit.collider)) return false;
            var side = Vector3.Cross(Vector3.up, normal).normalized;
            foreach (var corner in new[] { side * .9f + Vector3.up * .6f, side * .9f - Vector3.up * .6f,
                -side * .9f + Vector3.up * .6f, -side * .9f - Vector3.up * .6f })
            {
                var target = hit.point + corner;
                var direction = target + normal * -.3f - origin;
                if (!Physics.Raycast(origin, direction.normalized, out var other, direction.magnitude + .3f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || Moving(other.collider) ||
                    Mathf.Abs(Vector3.Dot(other.point - hit.point, normal)) > .06f || Vector3.Dot(other.normal, normal) < .95f)
                    return false;
            }
            return true;
        }

        static bool Moving(Collider collider) => collider.attachedRigidbody || collider.GetComponentInParent<FloorDoor>() ||
            collider.GetComponentInParent<Station>();

        void Hint(RaycastHit hit)
        {
            var root = new GameObject("Ritual hint").transform;
            root.SetParent(transform, true);
            root.SetPositionAndRotation(hit.point + hit.normal * .025f, Quaternion.LookRotation(-hit.normal, Vector3.up));
            var backing = Glow(Halo, false, 0);
            Sprite("Glow", root, backing, new Vector3(0, .05f, .01f), new Vector2(2.1f, 1.5f));
            var mic = Glow(Microphone, false, 0);
            var chat = Glow(Bubble, false, 0);
            Sprite("Microphone", root, mic, new Vector3(-.43f, .34f, 0), Vector2.one * .42f);
            Sprite("Chat", root, chat, new Vector3(.43f, .34f, 0), Vector2.one * .42f);
            hintGlyphs.Add((mic, chat, backing));
            hintKeys.Add((Label(root, "Radio key", new Vector3(-.43f, .06f, 0), "", .075f, Gold),
                Label(root, "Chat key", new Vector3(.43f, .06f, 0), "", .075f, Gold)));
            hintTexts.Add(Label(root, "Or", new Vector3(0, .34f, 0), "", .1f, Pale));
            hintTexts.Add(Label(root, "Start word", new Vector3(0, -.17f, 0), "", .3f, Gold));
            hintTexts.Add(Label(root, "Caption", new Vector3(0, -.45f, 0), "", .085f, Pale));
            hints.Add(root);
            Relabel();
        }

        // What the hints say depends on the language of the voice commands and on how the microphone opens.
        bool LabelsStale() => language != GameSettings.Language || radioMode != GameSettings.Data.radioMode ||
            !ReferenceEquals(radioBinding, RadioBinding());

        static string RadioBinding()
        {
            var bindings = GameSettings.Data.bindings;
            return bindings != null && RadioAction >= 0 && RadioAction < bindings.Length ? bindings[RadioAction] : null;
        }

        void Relabel()
        {
            language = GameSettings.Language;
            radioMode = GameSettings.Data.radioMode;
            radioBinding = RadioBinding();
            int index = System.Array.IndexOf(VoiceLexicon.Languages, VoiceLexicon.Resolve(language));
            string[] or = { "или", "or", "немесе" };
            string[] caption = { "скажите или напишите в чат", "say it or type it in the chat", "айтыңыз немесе чатқа жазыңыз" };
            for (int i = 0; i + 2 < hintTexts.Count; i += 3)
            {
                hintTexts[i].text = or[index];
                hintTexts[i + 1].text = VoiceLexicon.RitualCaption(-1, language);
                hintTexts[i + 2].text = caption[index];
            }
            // With voice activation the microphone is always on and needs no key.
            string radio = GameSettings.Data.radioMode == RadioKey.VoiceActivation ? "" : CrewControls.Label("radio");
            foreach (var (radioKey, chatKey) in hintKeys)
            {
                radioKey.text = radio;
                chatKey.text = "Enter";
            }
            foreach (var slot in new[] { shown, leaving })
                if (slot != null && slot.word >= 0) slot.text.text = VoiceLexicon.RitualCaption(slot.word, language);
        }

        // Building blocks -----------------------------------------------------------------------------------------

        Material Glow(Texture texture, bool beam, float flow)
        {
            var material = new Material(Resources.Load<Shader>("MeowDeep/RitualGlow")) { name = "Ritual glow" };
            if (texture) material.mainTexture = texture;
            material.SetFloat("_Beam", beam ? 1 : 0);
            material.SetFloat("_Flow", flow);
            owned.Add(material);
            return material;
        }

        static Transform Sprite(string name, Transform parent, Material material, Vector3 position, Vector2 size)
        {
            var face = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            face.SetParent(parent, false);
            face.localPosition = position - Vector3.up * size.y * .5f;
            face.localScale = new Vector3(size.x, size.y, 1);
            face.GetComponent<MeshFilter>().sharedMesh = quad;
            var renderer = face.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return face;
        }

        static TextMesh Label(Transform parent, string name, Vector3 position, string text, float lineHeight, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var label = go.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = text;
            label.fontSize = 96;
            label.characterSize = lineHeight * 10f / label.fontSize;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = color;
            return label;
        }

        static Color Alpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        // A unit quad standing on its lower edge: x in [-0.5, 0.5], y in [0, 1], facing -Z.
        static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "Ritual quad" };
            mesh.vertices = new[] { new Vector3(-.5f, 0), new Vector3(.5f, 0), new Vector3(-.5f, 1), new Vector3(.5f, 1) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Glyphs drawn from signed distances, in a square of side 1 centred on the origin -------------------------

        static Texture2D Microphone => microphone ? microphone : microphone = Draw("Microphone", p =>
        {
            float head = Capsule(p, new Vector2(0, .05f), new Vector2(0, .26f), .13f);
            float cradle = Mathf.Abs(Vector2.Distance(p, new Vector2(0, .12f)) - .25f) - .035f;
            // Only the lower half of the ring holds the head.
            cradle = Mathf.Max(cradle, p.y - .12f);
            float stem = Box(p - new Vector2(0, -.21f), new Vector2(.035f, .08f));
            float foot = Box(p - new Vector2(0, -.31f), new Vector2(.16f, .035f));
            return Mathf.Min(Mathf.Min(head, cradle), Mathf.Min(stem, foot));
        });

        static Texture2D Bubble => bubble ? bubble : bubble = Draw("Chat", p =>
        {
            float body = Mathf.Abs(Box(p - new Vector2(0, .08f), new Vector2(.36f, .22f)) - .07f) - .035f;
            float tail = Triangle(p, new Vector2(-.22f, -.16f), new Vector2(-.3f, -.38f), new Vector2(-.04f, -.16f));
            float dots = Mathf.Min(Vector2.Distance(p, new Vector2(-.17f, .08f)),
                Mathf.Min(Vector2.Distance(p, new Vector2(0, .08f)), Vector2.Distance(p, new Vector2(.17f, .08f)))) - .05f;
            return Mathf.Min(Mathf.Min(body, tail), dots);
        });

        static Texture2D Halo => halo ? halo : halo = Draw("Halo", p => Mathf.Lerp(-.5f, 0, p.magnitude * 2f), .5f);

        static Texture2D Draw(string name, System.Func<Vector2, float> distance, float softness = .012f)
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + .5f) / size - .5f, (y + .5f) / size - .5f);
                    float d = distance(p);
                    float a = softness >= .5f ? Mathf.Clamp01(-d * 2f) * Mathf.Clamp01(-d * 2f) : Mathf.Clamp01(.5f - d / softness);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static float Box(Vector2 p, Vector2 half)
        {
            var q = new Vector2(Mathf.Abs(p.x) - half.x, Mathf.Abs(p.y) - half.y);
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0);
        }

        static float Capsule(Vector2 p, Vector2 a, Vector2 b, float radius)
        {
            var pa = p - a;
            var ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - radius;
        }

        static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Edge(Vector2 from, Vector2 to)
            {
                var e = to - from;
                var n = new Vector2(e.y, -e.x).normalized;
                return Vector2.Dot(p - from, n);
            }
            // Counter-clockwise vertices give negative distances inside.
            float sign = Mathf.Sign((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            return Mathf.Max(Edge(a, b) * sign, Mathf.Max(Edge(b, c) * sign, Edge(c, a) * sign));
        }
    }
}
