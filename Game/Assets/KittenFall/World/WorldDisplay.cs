using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // The scene owns the positions of the fixtures. Only the host owns their game state.
    // Runs after ActorStage has placed the camera for this frame: a carried artifact follows the camera,
    // and reading last frame's camera pose made it lag a frame behind and leave a ghostly trail.
    [DefaultExecutionOrder(210)]
    public sealed class WorldDisplay : MonoBehaviour
    {
        public GameObject[] items;
        public Renderer[] socketLamps;
        public GameObject[] offerings = System.Array.Empty<GameObject>();
        public Renderer exitLamp;
        public Material openMaterial, closedMaterial;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock warningBlock;
        private List<(Renderer renderer, int slot, Color emission)>[] warningSurfaces;
        private float[] warningStrengths;
        private Collider[] hitBoxes;
        private Vector3[] socketOffsets, baseScales;
        private Light flashLight;
        private AudioSource bellSource;
        private int bellEpoch = -1, lastBellPulse;
        private ExpeditionChest[] chests;

        private void Awake()
        {
            var map = GetComponent<WorldMap>();
            chests = map.chests;
            hitBoxes = new Collider[items.Length];
            socketOffsets = new Vector3[items.Length];
            baseScales = new Vector3[items.Length];
            warningBlock = new MaterialPropertyBlock();
            warningSurfaces = new List<(Renderer, int, Color)>[items.Length];
            warningStrengths = new float[items.Length];
            for (int i=0; i<items.Length; i++)
            {
                var view = items[i];
                baseScales[i] = view.transform.localScale;
                if (i is 0 or 4) CacheWarningSurfaces(i, view);
                if (view.TryGetComponent<SphereCollider>(out var legacy)) legacy.enabled = false;
                hitBoxes[i] = AddPickupBox(view);
                hitBoxes[i].enabled = false;
                if (map.floor == 5 && i < 5)
                {
                    var bounds = MeshBounds(view.transform);
                    var foot = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                    socketOffsets[i] = Vector3.Scale(foot, view.transform.lossyScale);
                }
            }
            foreach (var offering in offerings)
                if (offering) offering.SetActive(false);
            var source = new GameObject("Ocular flash");
            source.transform.SetParent(transform);
            flashLight = source.AddComponent<Light>();
            flashLight.range = 4.3f;
            flashLight.color = new Color(.78f,.93f,1f);
            flashLight.enabled = false;
        }

        private void CacheWarningSurfaces(int index, GameObject view)
        {
            var surfaces = new List<(Renderer, int, Color)>();
            foreach (var renderer in view.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int slot = 0; slot < materials.Length; slot++)
                {
                    var material = materials[slot];
                    if (material && material.HasProperty(EmissionColor) && material.IsKeywordEnabled("_EMISSION"))
                        surfaces.Add((renderer, slot, material.GetColor(EmissionColor)));
                }
            }
            warningSurfaces[index] = surfaces;
        }

        private static float WarningStrength(Relic relic, CrewMember carrier, bool transitioning)
        {
            if (transitioning || carrier == null || !relic.active || carrier.hp <= 0 || carrier.held != relic.id) return 0f;
            float duration = relic.id == 1 ? 1.2f : 1f;
            float start = RelicRules.EffectInterval(relic.id) - duration;
            float progress = Mathf.Clamp01((carrier.carryElapsed - start) / duration);
            if (relic.id == 1) return 2.5f * Mathf.SmoothStep(0f, 1f, progress);
            return .75f * (1f - Mathf.Cos(4f * Mathf.PI * progress));
        }

        private void SetWarning(int index, float strength)
        {
            if (strength == warningStrengths[index]) return;
            warningStrengths[index] = strength;
            foreach (var (renderer, slot, emission) in warningSurfaces[index])
            {
                if (!renderer) continue;
                if (strength > 0f)
                    warningBlock.SetColor(EmissionColor, emission * (1f + strength));
                renderer.SetPropertyBlock(strength > 0f ? warningBlock : null, slot);
            }
        }

        private void ClearWarnings()
        {
            if (warningStrengths == null) return;
            for (int i = 0; i < items.Length; i++)
                SetWarning(i, 0f);
        }

        private void OnDisable() => ClearWarnings();

        internal static BoxCollider AddPickupBox(GameObject view)
        {
            var bounds = MeshBounds(view.transform);
            var hit = view.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.center = bounds.center;
            hit.size = Vector3.Max(bounds.size, Vector3.one * .06f);
            return hit;
        }

        // Bounds of the meshes below root in its own space, including inactive scene instances.
        public static Bounds MeshBounds(Transform root)
        {
            bool any = false;
            var result = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh) continue;
                var mesh = filter.sharedMesh.bounds;
                var toRoot = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = mesh.center + Vector3.Scale(mesh.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    point = toRoot.MultiplyPoint3x4(point);
                    if (!any) { result = new Bounds(point, Vector3.zero); any = true; }
                    else result.Encapsulate(point);
                }
            }
            return any ? result : new Bounds(Vector3.zero, Vector3.one * .3f);
        }

        private void LateUpdate()
        {
            var session = Expedition.I;
            if (session == null || session.State.scene != gameObject.scene.name)
            {
                if (bellSource && bellSource.isPlaying) bellSource.Stop();
                flashLight.enabled = false;
                ClearWarnings();
                return;
            }
            var state = session.State;
            for (int i = 0; i < chests.Length; i++)
                chests[i].Show(state, i);
            if (bellEpoch != state.sceneEpoch)
            {
                if (bellSource && bellSource.isPlaying) bellSource.Stop();
                bellEpoch = state.sceneEpoch;
                lastBellPulse = 0;
            }
            for (int i=0; i<items.Length; i++)
            {
                var view = items[i];
                var relic = i < state.items.Length ? state.items[i] : null;
                bool seated = relic != null && !relic.active && state.floor == 5 && relic.id is >= 1 and <= 5 &&
                    (state.fusedParts & (1 << (relic.id - 1))) != 0;
                // After the altar ritual the seated artifacts merge into the last one and are gone.
                float merged = seated ? AltarRitual.Merged(state) : 0;
                seated |= relic != null && !relic.active && state.floor is >= 1 and <= 4 &&
                    state.exitOpen && relic.id == state.floor;
                bool visible = relic != null && (relic.active || seated && merged < 1);
                if (view.activeSelf != visible) view.SetActive(visible);
                var carrier = !visible || string.IsNullOrEmpty(relic.owner) ? null : state.Find(relic.owner);
                if (warningSurfaces[i] != null)
                    SetWarning(i, WarningStrength(relic, carrier, state.transitioning));
                if (!visible) continue;
                if (view.transform.localScale != baseScales[i]) view.transform.localScale = baseScales[i];
                hitBoxes[i].enabled = !seated && carrier == null;
                if (seated && AltarRitual.Floating(state, i, out float lift, out float turn))
                {
                    // The awake altar lifts the artifact and turns it about the vertical axis through its middle.
                    // Once the ritual is done it flies into the hub over the central pedestal, shrinking away.
                    var spun = Quaternion.Euler(0, turn, 0) * relic.rotation;
                    float size = 1 - merged * merged;
                    var foot = Vector3.Lerp(relic.position + Vector3.up * lift, AltarRitual.Hub, Mathf.SmoothStep(0, 1, merged));
                    if (merged > 0) view.transform.localScale = baseScales[i] * Mathf.Max(.01f, size);
                    view.transform.SetPositionAndRotation(foot - spun * socketOffsets[i] * size, spun);
                }
                else if (seated)
                    view.transform.SetPositionAndRotation(relic.position - relic.rotation * socketOffsets[i], relic.rotation);
                else if (carrier != null && carrier.id == session.LocalId && ActorStage.PlayerCamera != null)
                    ActorStage.HoldInView(view.transform, new Vector3(.21f,-.24f,.48f), Quaternion.identity);
                else if (carrier != null)
                    ActorStage.DrawCarried(view.transform, carrier, Quaternion.identity);
                else if (relic.loose && LooseItems.Current)
                {
                    // Dropped or thrown: the host's rigid body owns the pose.
                    LooseItems.Current.Pose(relic, out var position, out var rotation);
                    view.transform.SetPositionAndRotation(position, rotation);
                }
                else
                {
                    view.transform.position = relic.position;
                    view.transform.rotation = Quaternion.Euler(0,Time.time * 15f,0);
                }
                if (relic.id == 2) UpdateBell(view, relic, carrier, state.transitioning);
            }
            for (int i=0; i<socketLamps.Length; i++)
                SetLamp(socketLamps[i], (state.sockets & 1<<i) != 0);
            SetLamp(exitLamp, state.exitOpen);
            flashLight.enabled = false;
            foreach (var actor in state.crew)
            {
                float glow = actor.flash - (RelicRules.BlindDuration - .8f);
                if (glow <= 0f) continue;
                flashLight.transform.position = actor.position + Vector3.up;
                flashLight.intensity = 3.2f * Mathf.Clamp01(glow / .45f);
                flashLight.enabled = true;
                break;
            }
        }

        private void UpdateBell(GameObject view, Relic relic, CrewMember carrier, bool transitioning)
        {
            bool ringing = carrier != null && carrier.hp > 0 && carrier.held == relic.id && !transitioning;
            if (!ringing)
            {
                if (bellSource && bellSource.isPlaying) bellSource.Stop();
            }
            else if (relic.bellPulse != lastBellPulse && relic.bellPulse > 0)
            {
                if (!bellSource) bellSource = Soundscape.AttachBell(view);
                if (bellSource && bellSource.clip) bellSource.Play();
            }
            lastBellPulse = relic.bellPulse;
        }

        private void SetLamp(Renderer lamp, bool active)
        {
            if (!lamp) return;
            var selected = active ? openMaterial : closedMaterial;
            if (lamp.sharedMaterial != selected) lamp.sharedMaterial = selected;
        }
    }
}
