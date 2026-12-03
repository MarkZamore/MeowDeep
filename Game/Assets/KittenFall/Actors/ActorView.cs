using UnityEngine;
using UnityEngine.Rendering;

namespace MeowDeep
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class ActorView : MonoBehaviour
    {
        public string Id { get; private set; }
        public CharacterController Controller { get; private set; }

        Transform visual;
        Animator animator;
        Transform head, leftArm, rightArm;
        Vector3 restPosition;
        Quaternion restRotation, headRest, leftRest, rightRest;
        Renderer[] surfaces;
        MaterialPropertyBlock ink;
        float stepTravel, noiseTravel;
        int foot, lastColor = -1, lastAnimation;
        Vector3 previousVisual;
        bool initialized, wasHidden;

        internal void Bind(CrewMember member)
        {
            Id = member.id;
            Controller = GetComponent<CharacterController>();
            Controller.radius = ActorTuning.CapsuleRadius;
            Controller.skinWidth = .025f;
            Controller.stepOffset = .20f;
            Controller.minMoveDistance = 0;
            Resize(member.height);
            visual = AttachVisual(transform, "Cat");
            animator = visual.GetComponentInChildren<Animator>();
            foreach (Transform bone in visual.GetComponentsInChildren<Transform>())
            {
                if (bone.name.Equals("head", System.StringComparison.OrdinalIgnoreCase)) head = bone;
                else if (bone.name == "arm.L") leftArm = bone;
                else if (bone.name == "arm.R") rightArm = bone;
            }
            if (leftArm) leftRest = leftArm.localRotation;
            if (rightArm) rightRest = rightArm.localRotation;
            restPosition = visual.localPosition;
            restRotation = visual.localRotation;
            if (head) headRest = head.localRotation;
            surfaces = visual.GetComponentsInChildren<Renderer>();
            ink = new MaterialPropertyBlock();
            Place(member.position);
            previousVisual = member.position;
            initialized = true;
        }

        internal static Transform AttachVisual(Transform parent, string prefabName)
        {
            var prefab = Resources.Load<GameObject>("MeowDeep/" + prefabName);
            if (prefab) return Instantiate(prefab, parent, false).transform;
            // A missing art asset remains visible when previewing a work-in-progress scene.
            GameObject pod = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            pod.name = "Visual";
            var shape = pod.GetComponent<Collider>();
            shape.enabled = false;
            Destroy(shape);
            pod.transform.SetParent(parent, false);
            pod.transform.localPosition = Vector3.up * .5f;
            pod.transform.localScale = Vector3.one * .5f;
            return pod.transform;
        }

        public void Place(Vector3 feet)
        {
            if ((transform.position - feet).sqrMagnitude < .000001f) return;
            bool on = Controller.enabled;
            Controller.enabled = false;
            transform.position = feet;
            Controller.enabled = on;
        }

        public void Resize(float h)
        {
            h = Mathf.Clamp(h, ActorTuning.CrouchHeight, ActorTuning.StandingHeight);
            if (Mathf.Approximately(h, Controller.height)) return;
            Controller.height = h;
            Controller.center = new Vector3(0, h * .5f, 0);
        }

        internal void TrackNoise(float distance, bool sprint)
        {
            noiseTravel += distance;
            while (noiseTravel >= ActorTuning.StepDistance)
            {
                noiseTravel -= ActorTuning.StepDistance;
                CrewMotion.Noise(transform.position, sprint ? ActorTuning.RunningNoise : ActorTuning.WalkingNoise);
            }
        }

        internal void Present(CrewMember actor, bool firstPerson)
        {
            if (!initialized) return;
            if (actor.hp <= 0)
            {
                Controller.enabled = false;
                visual.gameObject.SetActive(false);
                previousVisual = actor.position;
                return;
            }
            Resize(actor.height);
            Place(actor.position);
            Controller.enabled = true;
            visual.gameObject.SetActive(true);
            transform.rotation = Quaternion.Euler(0, actor.yaw, 0);
            if (wasHidden != firstPerson)
            {
                foreach (var surface in surfaces)
                    surface.shadowCastingMode = firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                wasHidden = firstPerson;
            }
            if (actor.color != lastColor)
            {
                lastColor = actor.color;
                ApplyFur(actor.color);
            }
            if (animator)
            {
                string state = actor.crouched ? "Crouch" : actor.sprinting ? "Run" :
                    ActorTuning.Horizontal(actor.velocity).sqrMagnitude > .12f ? "Walk" : actor.held != 0 ? "Hold" : "Idle";
                int hash = Animator.StringToHash(state);
                if (hash != lastAnimation && animator.HasState(0, hash)) animator.CrossFadeInFixedTime(hash, .10f);
                lastAnimation = hash;
            }
            if (head && animator) head.localRotation = headRest * Quaternion.AngleAxis(actor.pitch * .37f, Vector3.right);
            Pose(actor);
            float distance = ActorTuning.Horizontal(actor.position - previousVisual).magnitude;
            previousVisual = actor.position;
            if (distance < 2f && actor.grounded && !actor.crouched)
            {
                stepTravel += distance;
                while (stepTravel >= ActorTuning.StepDistance)
                {
                    stepTravel -= ActorTuning.StepDistance;
                    Soundscape.Step(actor.position, foot++ % 3);
                }
            }
        }

        void ApplyFur(int color)
        {
            foreach (var surface in surfaces)
            {
                var slots = surface.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var material = slots[i];
                    if (!material || material.name.IndexOf("fur", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var tint = color == 0 ? Color.white : new Color(.22f, .23f, .26f);
                    var prop = material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
                    if (!material.HasProperty(prop)) continue;
                    surface.GetPropertyBlock(ink, i);
                    ink.SetColor(prop, material.GetColor(prop) * tint);
                    surface.SetPropertyBlock(ink, i);
                }
            }
        }

        void Pose(CrewMember actor)
        {
            Quaternion rotation = Quaternion.identity;
            Vector3 offset = Vector3.zero;
            if (actor.emoteTime > 0 && actor.emote >= 0)
            {
                float blend = Mathf.Clamp01(actor.emoteTime * 4f);
                float wave = Mathf.Sin(actor.emoteTime * 12f);
                switch (actor.emote)
                {
                    case 0: rotation = Quaternion.Euler(18, -10, -14); break;
                    case 1: rotation = Quaternion.Euler(42, 0, 0); break;
                    case 2: rotation = Quaternion.Euler(-9, wave * 17, wave * 9); offset.y = Mathf.Abs(wave) * .10f; break;
                    case 3: rotation = Quaternion.Euler(0, wave * 27, wave * 19); break;
                }
                rotation = Quaternion.Slerp(Quaternion.identity, rotation, blend);
            }
            if (actor.emoteTime > 0)
            {
                float wave = Mathf.Sin(actor.emoteTime * 12f);
                switch (actor.emote)
                {
                    case 0:
                        Twist(rightArm, rightRest, -130, -18);
                        if (head) head.localRotation = headRest * Quaternion.Euler(20, 0, 12);
                        break;
                    case 1: Twist(rightArm, rightRest, -65, -28); break;
                    case 2:
                        Twist(leftArm, leftRest, -115, 38 + wave * 18);
                        Twist(rightArm, rightRest, -115, -38 - wave * 18);
                        break;
                    case 3:
                        Twist(leftArm, leftRest, -64 - wave * 52, 42);
                        Twist(rightArm, rightRest, -64 + wave * 52, -42);
                        break;
                }
            }
            else if (actor.held > 0)
            {
                // Keep the paws around the relic while the locomotion clip drives the feet.
                Twist(leftArm, leftRest, -69, -12);
                Twist(rightArm, rightRest, -69, 12);
            }
            visual.localRotation = restRotation * rotation;
            visual.localPosition = restPosition + offset;
        }

        static void Twist(Transform arm, Quaternion bind, float reach, float spread)
        {
            if (arm) arm.localRotation = bind * Quaternion.Euler(reach, 0, spread);
        }
    }
}
