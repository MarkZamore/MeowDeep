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
            for (int i=0; i<items.Length; i++)
            {
                var view = items[i];
                baseScales[i] = view.transform.localScale;
                hitBoxes[i] = view.GetComponent<SphereCollider>();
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
                bool visible = relic != null && (relic.active || seated && merged < 1);
                if (view.activeSelf != visible) view.SetActive(visible);
                if (!visible) continue;
                if (view.transform.localScale != baseScales[i]) view.transform.localScale = baseScales[i];
                var carrier = string.IsNullOrEmpty(relic.owner) ? null : state.Find(relic.owner);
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
                if (actor.flash <= 2.2f) continue;
                flashLight.transform.position = actor.position + Vector3.up;
                flashLight.intensity = 3.2f * Mathf.Clamp01((actor.flash-2.2f)/.45f);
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
