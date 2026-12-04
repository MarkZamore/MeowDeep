using System.Collections.Generic;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    // The floor puzzles in the pedestal rooms of floors 1-4. Each puzzle replaces the artist's pedestal of its
    // floor: the pedestal stays in the art but is turned off, and the puzzle's own pedestal holds the artifact.
    // The puzzle walls are turned off because the room has its own, and the floor 1 drawings move onto the
    // room walls. The poses are measured from the artist's pedestal, so a moved room takes its puzzle along.
    public static partial class PuzzleAssets
    {
        internal const string RoomPuzzle = "Room puzzle";

        // Per floor: the prefab, the offset of its origin from the artist's pedestal and its yaw. They fit the
        // 11 by 11 metre pedestal rooms with their key gates of the current art.
        static readonly (string prefab, Vector2 offset, float yaw)[] Rooms =
        {
            (PlatesPuzzle, new Vector2(-.14f, -1.6f), 0f),
            (BridgePuzzle, new Vector2(-.2f, -.18f), -90f),
            (RoutePuzzle, new Vector2(-.53f, -4.85f), 0f),
            (VanesPuzzle, new Vector2(-.05f, -3.57f), 0f),
        };

        // Batch and menu: put the puzzles into the saved layouts of floors 1-4 again and rebuild those floors.
        [MenuItem("MeowDeep/Place floor puzzles in pedestal rooms")]
        public static void PlaceFloorPuzzles()
        {
            EnsurePrefabs();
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
            EnsureFloorPuzzles();
            foreach (var old in layout.Cast<Transform>().Where(child => child.name == RoomPuzzle).ToArray())
                Object.DestroyImmediate(old.gameObject);
            var anchor = art.GetComponent<DungeonFloor>().anchors.Single(a => a.role == "pedestal").transform;
            float ground = HideArtistPedestal(art, anchor);

            var (prefab, offset, yaw) = Rooms[floor - 1];
            var puzzle = JamAssets.Place(prefab, new Vector3(anchor.position.x + offset.x, ground, anchor.position.z + offset.y), layout);
            puzzle.name = RoomPuzzle;
            puzzle.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var walls = puzzle.transform.Find(RoomWalls);
            if (walls) Turn(walls.gameObject, false);
            foreach (var drawing in puzzle.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Drawing ")).ToArray())
                Mount(drawing, art);
            foreach (var component in puzzle.GetComponentsInChildren<Component>(true))
                if (component) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            return puzzle;
        }

        // Turns off every piece of the art pedestal round the anchor and returns the floor height under it.
        static float HideArtistPedestal(Transform art, Transform anchor)
        {
            float ground = anchor.position.y - .89f;
            var pieces = new HashSet<GameObject> { anchor.gameObject };
            foreach (var renderer in art.GetComponentsInChildren<Renderer>())
            {
                var box = renderer.bounds;
                var apart = new Vector2(box.center.x - anchor.position.x, box.center.z - anchor.position.z);
                if (apart.magnitude < .3f && box.max.y < anchor.position.y + .3f && box.size.x < 2f && box.size.z < 2f)
                {
                    pieces.Add(renderer.gameObject);
                    ground = Mathf.Min(ground, box.min.y);
                }
            }
            foreach (var piece in pieces) Turn(piece, false);
            return Mathf.Max(ground, anchor.position.y - 1f);
        }

        // A drawing standing on its post moves back onto the wall behind it, if a wall stands within three metres.
        static void Mount(Transform drawing, Transform art)
        {
            var from = drawing.position + Vector3.up * 1.6f;
            var back = drawing.forward;
            float nearest = 3f;
            foreach (var renderer in art.GetComponentsInChildren<Renderer>())
            {
                var box = renderer.bounds;
                // Walls and pillars: tall and thin across at least one way.
                if (box.size.y < 2f || Mathf.Min(box.size.x, box.size.z) > 1.2f) continue;
                if (box.IntersectRay(new Ray(from, back), out float distance) && distance > .05f && distance < nearest) nearest = distance;
            }
            if (nearest >= 3f) return;
            // The slab's back stays a centimetre clear of the wall.
            drawing.position += back * (nearest - .12f);
            var post = drawing.Find(DrawingPost);
            if (post) Turn(post.gameObject, false);
        }

        static void Turn(GameObject piece, bool on)
        {
            piece.SetActive(on);
            if (PrefabUtility.IsPartOfPrefabInstance(piece)) PrefabUtility.RecordPrefabInstancePropertyModifications(piece);
        }
    }
}
