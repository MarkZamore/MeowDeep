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
        // The dais of the artist's altar is a little over 5 m across; the props of the hall lie further out.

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

    }
}
