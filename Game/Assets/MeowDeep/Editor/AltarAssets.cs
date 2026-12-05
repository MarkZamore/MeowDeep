using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // The altar ritual of the fifth floor (World/AltarRitual.cs) stands on the top of the central pedestal of the
    // artist's altar. The last artifact appears there, so ArtistFloors.Configure takes the key home from it.
    // The speech test room carries a copy of the same altar with its own five artifacts (CopyAltar).
    public static class AltarAssets
    {
        internal const string RitualName = "Altar ritual";
        const string FifthFloor = "Assets/MeowdeepLocations/Prefabs/Floor05.prefab";
        // The dais of the artist's altar is a little over 5 m across; the props of the hall lie further out.
        const float AltarRadius = 2.8f;

        // Batch and menu: put the ritual into the saved layout of floor 5 again and rebuild that floor.
        [MenuItem("MeowDeep/Place altar ritual on floor 5")]
        public static void PlaceAltarRitual()
        {
            const string path = "Assets/Rooms/Floor5/Layout.prefab";
            var layout = PrefabUtility.LoadPrefabContents(path);
            try
            {
                PlaceInLayout(layout.transform, layout.GetComponentInChildren<DungeonFloor>(true).transform);
                PrefabUtility.SaveAsPrefabAsset(layout, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(layout); }
            FloorCommands.RebuildFloors(5);
        }

        // Puts the ritual on the top of the central pedestal: the highest small piece of art right over the
        // altar anchor. The hall floor is where the altar's lowest piece stands.
        internal static AltarRitual PlaceInLayout(Transform layout, Transform art)
        {
            var anchor = art.GetComponent<DungeonFloor>().anchors.SingleOrDefault(a => a.role == "altar");
            if (!anchor)
            {
                foreach (var old in layout.Cast<Transform>().Where(child => child.name == RitualName).ToArray())
                    Object.DestroyImmediate(old.gameObject);
                return null;
            }
            return PlaceOver(layout, art, anchor.transform.position);
        }

        // The ritual on the top of the central pedestal of the altar art below art, centred at centre.
        static AltarRitual PlaceOver(Transform layout, Transform art, Vector3 centre)
        {
            foreach (var old in layout.Cast<Transform>().Where(child => child.name == RitualName).ToArray())
                Object.DestroyImmediate(old.gameObject);
            float top = float.NegativeInfinity, floor = float.PositiveInfinity;
            foreach (var renderer in art.GetComponentsInChildren<Renderer>())
            {
                var box = renderer.bounds;
                if (new Vector2(box.center.x - centre.x, box.center.z - centre.z).magnitude > .3f) continue;
                floor = Mathf.Min(floor, box.min.y);
                if (box.size.x < 1.5f && box.size.z < 1.5f) top = Mathf.Max(top, box.max.y);
            }
            if (float.IsInfinity(top)) throw new System.InvalidOperationException("Floor 5: no central pedestal at the altar");

            var ritual = new GameObject(RitualName).AddComponent<AltarRitual>();
            ritual.transform.SetParent(layout, false);
            ritual.transform.position = new Vector3(centre.x, top, centre.z);
            ritual.floorBelow = top - Mathf.Min(floor, top);
            return ritual;
        }

        // Copies the artist's altar of the fifth floor under parent: the dais, the five sockets and the central pedestal
        // with their colliders, its centre at centre on a floor at centre.y. Puts the ritual on it and, in its sockets,
        // copies of the five artifacts that only show: the practice altar of the speech test room.
        internal static AltarRitual CopyAltar(Transform parent, Vector3 centre)
        {
            var art = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>(FifthFloor));
            try
            {
                var floor = art.GetComponent<DungeonFloor>();
                var anchor = floor.anchors.Single(a => a && a.role == "altar").transform.position;
                // The hall floor of the fifth floor is at height 0.
                var shift = centre - new Vector3(anchor.x, 0, anchor.z);
                var group = new GameObject("Altar").transform;
                group.SetParent(parent, false);
                foreach (var renderer in art.GetComponentsInChildren<Renderer>())
                {
                    var box = renderer.bounds;
                    if (new Vector2(box.center.x - anchor.x, box.center.z - anchor.z).magnitude > AltarRadius || box.min.y > 2f) continue;
                    var copy = Object.Instantiate(renderer.gameObject, group, true);
                    copy.name = renderer.name;
                    copy.transform.position += shift;
                    foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true).Reverse()) Object.DestroyImmediate(behaviour);
                }
                var ritual = PlaceOver(group, group, centre);

                // The seats the host gives artifacts in the sockets (Expedition.SeatRelic): on top of the cushion, a
                // little outward, the face turned to the middle.
                var cushions = floor.anchors.Where(a => a && a.role == "altar_socket")
                    .Select(a => a.GetComponent<Renderer>().bounds).ToArray();
                var middle = cushions.Aggregate(Vector3.zero, (sum, box) => sum + box.center) / cushions.Length;
                ritual.seats = new Transform[cushions.Length];
                for (int i = 0; i < cushions.Length; i++)
                {
                    var outward = Vector3.ProjectOnPlane(cushions[i].center - middle, Vector3.up).normalized;
                    var seat = new GameObject("Artifact seat " + (i + 1)).transform;
                    seat.SetParent(group, false);
                    seat.SetPositionAndRotation(new Vector3(cushions[i].center.x, cushions[i].max.y, cushions[i].center.z) + outward * .08f + shift,
                        Quaternion.LookRotation(-outward, Vector3.up));
                    ritual.seats[i] = seat;
                    var view = (GameObject)PrefabUtility.InstantiatePrefab(Asset<GameObject>($"Assets/Artifacts/Relic{i % 5 + 1}.prefab"), seat);
                    PrefabUtility.UnpackPrefabInstance(view, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    view.name = "Artifact " + (i % 5 + 1);
                    // Only the look: no station to take it, no body to knock it off.
                    foreach (var behaviour in view.GetComponentsInChildren<MonoBehaviour>(true).Reverse()) Object.DestroyImmediate(behaviour);
                    foreach (var body in view.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(body);
                    foreach (var collider in view.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
                    foreach (var source in view.GetComponentsInChildren<AudioSource>(true)) Object.DestroyImmediate(source);
                    view.SetActive(true);
                    view.transform.localRotation = Quaternion.identity;
                    var bounds = WorldDisplay.MeshBounds(view.transform);
                    view.transform.localPosition = -Vector3.Scale(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), view.transform.localScale);
                }
                return ritual;
            }
            finally { Object.DestroyImmediate(art); }
        }
    }
}
