using System.Collections.Generic;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    // The supplied prefabs retain their poses in the artist's rooms and survive a scene rebuild.
    public static partial class PuzzleAssets
    {
        internal const string RoomPuzzle = "Room puzzle";

        static readonly string[] Rooms =
        {
            "Assets/MeowdeepPuzzleRooms/Prefabs/F01_Plates.prefab",
            "Assets/MeowdeepPuzzleRooms/Prefabs/F02_WeatherVanes.prefab",
            "Assets/MeowdeepRouteRoom/Prefabs/F03_Route.prefab",
            "Assets/MeowdeepBridgeRoom/Prefabs/F04_Bridge.prefab",
        };

        // Batch and menu: put the puzzles into the saved layouts of floors 1-4 again and rebuild those floors.
        [MenuItem("MeowDeep/Place floor puzzles in pedestal rooms")]
        public static void PlaceFloorPuzzles()
        {
            for (int floor = 1; floor <= Rooms.Length; floor++)
            {
                string path = $"Assets/Rooms/Floor{floor}/Layout.prefab";
                var layout = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    PlaceInRoom(layout.transform, layout.GetComponentInChildren<DungeonFloor>(true).transform, floor);
                    PrefabUtility.SaveAsPrefabAsset(layout, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(layout); }
            }
            FloorCommands.RebuildFloors(Enumerable.Range(1, Rooms.Length).ToArray());
        }

        // Puts the puzzle of the floor into the layout, in place of the artist's pedestal of its art.
        internal static GameObject PlaceInRoom(Transform layout, Transform art, int floor)
        {
            if (floor < 1 || floor > Rooms.Length) return null;
            foreach (var old in layout.Cast<Transform>().Where(child => child.name == RoomPuzzle).ToArray())
                Object.DestroyImmediate(old.gameObject);
            var anchor = art.GetComponent<DungeonFloor>().anchors.Single(a => a.role == "pedestal").transform;
            HideArtistPedestal(art, anchor);
            var prefab = JamAssets.Asset<GameObject>(Rooms[floor - 1]);
            var puzzle = JamAssets.Place(Rooms[floor - 1], prefab.transform.position, layout);
            puzzle.name = RoomPuzzle;
            puzzle.transform.localRotation = prefab.transform.rotation;
            foreach (var component in puzzle.GetComponentsInChildren<Component>(true))
                if (component) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            return puzzle;
        }

        // Turns off every piece of the art pedestal round the anchor and returns the floor height under it.
        static void HideArtistPedestal(Transform art, Transform anchor)
        {
            var pieces = new HashSet<GameObject> { anchor.gameObject };
            foreach (var renderer in art.GetComponentsInChildren<Renderer>())
            {
                var box = renderer.bounds;
                var apart = new Vector2(box.center.x - anchor.position.x, box.center.z - anchor.position.z);
                if (apart.magnitude < .3f && box.max.y < anchor.position.y + .3f && box.size.x < 2f && box.size.z < 2f)
                {
                    pieces.Add(renderer.gameObject);
                }
            }
            foreach (var piece in pieces) Turn(piece, false);
        }

        static void Turn(GameObject piece, bool on)
        {
            piece.SetActive(on);
            if (PrefabUtility.IsPartOfPrefabInstance(piece)) PrefabUtility.RecordPrefabInstancePropertyModifications(piece);
        }
    }
}
