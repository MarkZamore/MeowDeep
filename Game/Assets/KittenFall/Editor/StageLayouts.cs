using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MeowDeep.EditorTools
{
    internal static class StageLayouts
    {
        internal const string LabPath = "Assets/Rooms/Floor1/LabLayout.prefab";
        const int Columns = 3;
        const int Rows = 4;
        const float RowDepth = 12f;

        static readonly string[] ExtensionNames = {
            "Room04-Store", "Room05-Crossing", "Room06-Workshop",
            "Room07-Reliquary", "Room08-Passage", "Room09-Ward",
            "Room10-Archive", "Room11-Antechamber", "Room12-RitualHall"
        };

        static string RoomName(int index) => index < Columns
            ? StageKits.RoomNames[index] : ExtensionNames[index - Columns];

        internal static GameObject Build(int floor)
        {
            string directory = $"Assets/Rooms/Floor{floor}";
            var templates = StageKits.RoomNames.Select(name =>
                JamAssets.Asset<GameObject>($"{directory}/{name}.prefab")).ToArray();
            if (floor == 1) BuildLayout(templates, floor, true, LabPath);
            return BuildLayout(templates, floor, false, $"{directory}/Layout.prefab");
        }

        static GameObject BuildLayout(GameObject[] templates, int floor, bool lab, string path)
        {
            var layout = new GameObject(lab ? "LabLayout" : "Layout");
            try
            {
                int count = lab ? Columns : Columns * Rows;
                for (int index = 0; index < count; index++)
                {
                    int column = index % Columns;
                    int row = index / Columns;
                    var room = (GameObject)PrefabUtility.InstantiatePrefab(templates[column], layout.transform);
                    room.name = RoomName(index);
                    room.transform.localPosition = new Vector3(StageKits.RoomCentres[column], 0, row * RowDepth);
                    if (!lab) ConnectRow(room.transform, floor, row, column);
                }
                var saved = PrefabUtility.SaveAsPrefabAsset(layout, path, out bool success);
                if (!success || !saved) throw new IOException("Could not author layout " + path);
                return saved;
            }
            finally { Object.DestroyImmediate(layout); }
        }

        // Each row already has east-west passages. Two doors per shared wall give a return
        // route around a pursuer. In the sewers the dry side rooms connect the rows.
        static bool HasNorthDoor(int floor, int row, int column) =>
            row >= 0 && row < Rows - 1 && column != (floor == 4 ? 1 : (floor + row) % Columns);

        static void ConnectRow(Transform room, int floor, int row, int column)
        {
            // The south face of every added row shares the previous row's north wall.
            if (row > 0)
                foreach (Transform part in room)
                    if (part.name.StartsWith("South wall ", StringComparison.Ordinal))
                        DisablePanel(part);

            if (HasNorthDoor(floor, row, column))
            {
                // All selected panels are four metres wide. Leave the lamps and shelters
                // against the section of wall that remains beside the doorway.
                DisablePanel(room.Find(column == 1 ? "North wall 0" : "North wall 1"));
                MoveAlongWall(room.Find("North lantern"), column == 0 ? -3.7f : 2.8f);
                MoveAlongWall(room.Find("Shelter"), column == 1 ? 2.3f : 3.25f);
            }
            if (HasNorthDoor(floor, row - 1, column))
            {
                MoveAlongWall(room.Find("South lantern"), column == 0 ? -3.7f : 2.8f);
                if (column == 1) MoveAlongWall(room.Find("Workstation"), 2.4f);
            }
        }

        static void DisablePanel(Transform part)
        {
            part.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.gameObject);
        }

        static void MoveAlongWall(Transform part, float x)
        {
            var position = part.localPosition;
            position.x = x;
            part.localPosition = position;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }

        internal static void Configure(WorldMap map, Transform layout)
        {
            // Resolve positions in the authored rooms, so rotating or moving a room also
            // moves the associated gameplay fixtures when the floor is reassembled.
            var rooms = Enumerable.Range(0, Columns * Rows).Select(i =>
                layout.Find(RoomName(i)) ?? throw new InvalidDataException($"Missing {RoomName(i)} in {layout.name}")).ToArray();
            Vector3 Point(int room, float x = 0f, float z = 0f, float y = 0f) =>
                rooms[room - 1].TransformPoint(new Vector3(x, y, z));

            map.spawns = StageKits.Spawns.Select(p =>
                Point(1, p.x - StageKits.RoomCentres[0], p.z, p.y)).ToArray();
            int[] relicRooms = { 7, 9, 10, 7, 10 };
            map.parts = Enumerable.Repeat(Point(relicRooms[map.floor - 1], -.3f, 2f, .95f), 5).ToArray();
            map.handIn = Point(8, .5f, 1.9f, .9f);
            map.exit = Point(6, .4f, -2.2f, .15f);
            map.key = Point(12, 1.5f, .7f, .95f);
            if (map.floor == 5)
            {
                // Recovered fragments wait in the antechamber outside the socket room.
                map.parts[0] = Point(11, -2.1f, -2.5f, .95f);
                map.parts[1] = Point(11, 1.8f, -2.5f, .95f);
                map.parts[2] = Point(11, -2.1f, 2.5f, .95f);
                map.parts[3] = Point(11, 1.8f, 2.5f, .95f);
                map.sockets = Enumerable.Range(0, 5).Select(i => Point(12, -2.7f, -3.6f + 1.8f * i, .8f)).ToArray();
            }

            map.enemySpawns = new[] {
                Point(9, 1, 2), Point(7, 1, -2), Point(12, 1.5f, -2), Point(10, -1, -2),
                Point(3, 1, 2), Point(4, 1, -2), Point(8, -.8f, -2.5f)
            };
            map.enemy = map.enemySpawns[0];
            map.chestSpots = new[] {
                Point(3, -2, 2.4f), Point(4, -2.5f, 2.2f), Point(6, 2.3f, 2.3f),
                Point(7, -2.5f, -2.3f), Point(9, -2.5f, 2.4f), Point(10, 2.5f, -2)
            };
            map.patrol = new[] {
                Point(9), Point(8), Point(7), Point(4), Point(1), Point(2), Point(3),
                Point(6), Point(5), Point(8), Point(11), Point(10), Point(11), Point(12)
            };
            map.guardPatrol = map.floor == 4
                ? new[] { Point(8, -.6f, 3f), Point(7, 3f, 0), Point(8, .4f, -1.5f), Point(9, -2.8f, 0) }
                : new[] { Point(12, 1, -1), Point(12, .5f, 2.5f), Point(11), Point(9, 1, -.5f) };
        }
    }
}
