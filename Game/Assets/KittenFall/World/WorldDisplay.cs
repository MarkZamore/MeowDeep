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
        private Light flashLight;
        private AudioSource bellSource;
        private int bellEpoch = -1, lastBellPulse;
        private ExpeditionChest[] chests;

        private void Awake()
        {
            hitBoxes = new Collider[items.Length];
            for (int i=0; i<items.Length; i++)
                hitBoxes[i] = items[i].GetComponent<Collider>();
            var source = new GameObject("Ocular flash");
            source.transform.SetParent(transform);
            flashLight = source.AddComponent<Light>();
            flashLight.range = 4.3f;
            flashLight.color = new Color(.78f,.93f,1f);
            flashLight.enabled = false;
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
            if (chests == null)
            {
                var spots = GetComponent<WorldMap>().chestSpots;
                chests = new ExpeditionChest[spots.Length];
                if (spots.Length > 0)
                {
                    var prefab = Resources.Load<GameObject>("ExpeditionChest").GetComponent<ExpeditionChest>();
                    for (int i = 0; i < spots.Length; i++)
                    {
                        var chest = Instantiate(prefab, spots[i], Quaternion.identity, transform);
                        chest.GetComponent<Station>().index = i;
                        chests[i] = chest;
                    }
                }
                KeyChest.Prepare(gameObject.scene);
            }
            for (int i = 0; i < chests.Length; i++)
                chests[i].Show((state.openedChests & (1 << i)) != 0, i == state.mimicChestIndex);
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
                bool visible = relic != null && relic.active;
                if (view.activeSelf != visible) view.SetActive(visible);
                if (!visible) continue;
                var carrier = string.IsNullOrEmpty(relic.owner) ? null : state.Find(relic.owner);
                hitBoxes[i].enabled = carrier == null;
                if (carrier != null && carrier.id == session.LocalId && ActorStage.PlayerCamera != null)
                {
                    var camera = ActorStage.PlayerCamera.transform;
                    view.transform.SetPositionAndRotation(camera.TransformPoint(.21f,-.24f,.48f),camera.rotation);
                }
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
            for (int i = 0; i < offerings.Length; i++)
            {
                bool filled = (state.sockets & (1 << i)) != 0;
                if (offerings[i].activeSelf != filled) offerings[i].SetActive(filled);
            }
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
