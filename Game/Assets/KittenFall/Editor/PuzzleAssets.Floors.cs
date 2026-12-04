using System.IO;
using UnityEditor;
using UnityEngine;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // The four floor puzzles as whole prefabs: put one into a floor scene, move it with the map and rebake the
    // navigation. Each one holds the floor's artifact on a pedestal that opens when the puzzle is solved.
    // Plates, the lever, crates, the pedestal and the vanes are nested prefabs, so new art for them reaches
    // every puzzle. The blocks, walls and signs are simple shapes for the artists to replace.
    public static partial class PuzzleAssets
    {
        internal const string PuzzleFolder = "Assets/Environment/Puzzles";
        internal const string PedestalPrefab = PuzzleFolder + "/PuzzlePedestal.prefab";
        internal const string VanePrefab = PuzzleFolder + "/WeatherVane.prefab";
        internal const string PlatesPuzzle = PuzzleFolder + "/Floor1Plates.prefab";
        internal const string BridgePuzzle = PuzzleFolder + "/Floor2Bridge.prefab";
        internal const string RoutePuzzle = PuzzleFolder + "/Floor3Route.prefab";
        internal const string VanesPuzzle = PuzzleFolder + "/Floor4Vanes.prefab";

        // Floor 2: the banks, islands and the bridge deck stand this high above the chasm floor.
        internal const float BankHeight = 1f;
        // Shapes that only close the puzzle into a room of its own. Placed inside a floor room they are turned off.
        internal const string RoomWalls = "Walls (remove inside a room)";
        internal const string DrawingPost = "Post (remove on a wall)";

        enum Glyph { Circle, Diamond, Cross, Bars, Chevron }

        static void EnsureFloorPuzzles()
        {
            ReachAssets.EnsurePrefabs();
            Directory.CreateDirectory(PuzzleFolder);
            if (!Exists(PedestalPrefab)) BuildPedestal();
            if (!Exists(VanePrefab)) BuildVane();
            if (!Exists(PlatesPuzzle)) BuildPlatesPuzzle();
            if (!Exists(BridgePuzzle)) BuildBridgePuzzle();
            if (!Exists(RoutePuzzle)) BuildRoutePuzzle();
            if (!Exists(VanesPuzzle)) BuildVanesPuzzle();
        }

        // Batch: write every floor puzzle prefab again from this code. Edits saved in them are lost.
        public static void RebuildFloorPuzzles()
        {
            EnsurePrefabs();
            BuildPedestal();
            BuildVane();
            BuildPlatesPuzzle();
            BuildBridgePuzzle();
            BuildRoutePuzzle();
            BuildVanesPuzzle();
            AssetDatabase.SaveAssets();
        }

        static bool Exists(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        static GameObject Nest(string path, Transform parent, Vector3 position, float yaw = 0f)
        {
            var instance = Place(path, position, parent);
            instance.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return instance;
        }

        static T Join<T>(GameObject instance, string group) where T : Mechanism
        {
            var part = instance.GetComponent<T>();
            part.Group = group;
            return part;
        }

        // Nested prefabs keep only the changes recorded as overrides.
        static void Save(GameObject root, string path)
        {
            foreach (var component in root.GetComponentsInChildren<Component>(true))
                if (component && PrefabUtility.IsPartOfPrefabInstance(component))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            SavePrefab(root, path);
        }

        static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, string material, bool solid = true) =>
            Shape(name, PrimitiveType.Cube, parent, (min + max) * .5f, max - min, material, solid);

        static TextMesh Label(string name, Transform parent, Vector3 position, Quaternion rotation, string text,
            float lineHeight, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            var label = go.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = text;
            label.fontSize = 64;
            label.characterSize = lineHeight * 10f / label.fontSize;
            label.anchor = anchor;
            label.alignment = anchor is TextAnchor.UpperLeft or TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
            label.color = color;
            return label;
        }

        // Chalk strokes lying in the holder's XZ plane, size wide; the holder's +Z is the top of the drawing.
        static void Draw(Glyph glyph, Transform holder, float size, string material)
        {
            float width = size * .07f;
            void Stroke(float ax, float az, float bx, float bz)
            {
                var a = new Vector2(ax, az) * size;
                var b = new Vector2(bx, bz) * size;
                var stroke = Shape("Stroke", PrimitiveType.Cube, holder, new Vector3((a.x + b.x) * .5f, 0, (a.y + b.y) * .5f),
                    new Vector3(width, .004f, Vector2.Distance(a, b) + width), material, false);
                stroke.transform.localRotation = Quaternion.Euler(0, Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg, 0);
            }
            switch (glyph)
            {
                case Glyph.Circle:
                    for (int i = 0; i < 16; i++)
                    {
                        float from = i / 16f * Mathf.PI * 2f, to = (i + 1) / 16f * Mathf.PI * 2f;
                        Stroke(Mathf.Sin(from) * .4f, Mathf.Cos(from) * .4f, Mathf.Sin(to) * .4f, Mathf.Cos(to) * .4f);
                    }
                    break;
                case Glyph.Diamond:
                    Stroke(0, .42f, .42f, 0); Stroke(.42f, 0, 0, -.42f); Stroke(0, -.42f, -.42f, 0); Stroke(-.42f, 0, 0, .42f);
                    break;
                case Glyph.Cross:
                    Stroke(-.42f, 0, .42f, 0); Stroke(0, -.42f, 0, .42f);
                    break;
                case Glyph.Bars:
                    Stroke(-.4f, .3f, .4f, .3f); Stroke(-.4f, 0, .4f, 0); Stroke(-.4f, -.3f, .4f, -.3f);
                    break;
                case Glyph.Chevron:
                    Stroke(-.4f, -.25f, 0, .32f); Stroke(0, .32f, .4f, -.25f);
                    break;
            }
        }

        // A standing board with paper on its face, the face towards the reader at its local -Z.
        static Transform Board(string name, Transform parent, Vector3 position, float yaw, Vector2 size, float height)
        {
            var board = new GameObject(name).transform;
            board.SetParent(parent, false);
            board.SetLocalPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            Shape("Stand", PrimitiveType.Cube, board, new Vector3(0, (height - size.y * .5f) * .5f, .06f),
                new Vector3(.14f, height - size.y * .5f, .14f), "Pine");
            Shape("Board", PrimitiveType.Cube, board, new Vector3(0, height, .06f), new Vector3(size.x + .1f, size.y + .1f, .08f), "Pine");
            var sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sheet.name = "Paper";
            Object.DestroyImmediate(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(board, false);
            sheet.transform.localPosition = new Vector3(0, height, .015f);
            sheet.transform.localScale = new Vector3(size.x, size.y, 1);
            sheet.GetComponent<Renderer>().sharedMaterial = Mat("Paper");
            return board;
        }

        // A column with the artifact spot on top under a cage of bars. The cage's box collider keeps eyes and
        // paws away from the artifact until it sinks into the column.
        static void BuildPedestal()
        {
            var root = new GameObject("Puzzle pedestal");
            var pedestal = root.AddComponent<PuzzlePedestal>();
            Shape("Base", PrimitiveType.Cube, root.transform, new Vector3(0, .06f, 0), new Vector3(.8f, .12f, .8f), "Slate");
            Shape("Column", PrimitiveType.Cube, root.transform, new Vector3(0, .54f, 0), new Vector3(.6f, .84f, .6f), "Slate");
            Shape("Cap", PrimitiveType.Cube, root.transform, new Vector3(0, .99f, 0), new Vector3(.72f, .06f, .72f), "Brass");
            var spot = new GameObject("Artifact spot").transform;
            spot.SetParent(root.transform, false);
            spot.localPosition = new Vector3(0, 1.27f, 0);
            var lamps = new[]
            {
                Shape("Indicator", PrimitiveType.Sphere, root.transform, new Vector3(0, .8f, -.31f), Vector3.one * .09f, OffLamp, false)
                    .GetComponent<Renderer>(),
                Shape("Back indicator", PrimitiveType.Sphere, root.transform, new Vector3(0, .8f, .31f), Vector3.one * .09f, OffLamp, false)
                    .GetComponent<Renderer>()
            };

            var cage = new GameObject("Cage");
            cage.transform.SetParent(root.transform, false);
            cage.transform.localPosition = new Vector3(0, 1.03f, 0);
            var body = cage.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var shield = cage.AddComponent<BoxCollider>();
            shield.center = new Vector3(0, .27f, 0);
            shield.size = new Vector3(.52f, .54f, .52f);
            foreach (float x in new[] { -.24f, -.08f, .08f, .24f })
                foreach (float z in new[] { -.24f, -.08f, .08f, .24f })
                    if (Mathf.Abs(x) > .2f || Mathf.Abs(z) > .2f)
                        Shape("Bar", PrimitiveType.Cube, cage.transform, new Vector3(x, .27f, z), new Vector3(.03f, .54f, .03f), "Brass", false);
            foreach (float side in new[] { -.24f, .24f })
            {
                Shape("Top rail", PrimitiveType.Cube, cage.transform, new Vector3(0, .54f, side), new Vector3(.51f, .035f, .035f), "Brass", false);
                Shape("Top rail", PrimitiveType.Cube, cage.transform, new Vector3(side, .54f, 0), new Vector3(.035f, .035f, .51f), "Brass", false);
            }
            Shape("Top bar", PrimitiveType.Cube, cage.transform, new Vector3(0, .54f, 0), new Vector3(.51f, .03f, .03f), "Brass", false);
            Shape("Top bar", PrimitiveType.Cube, cage.transform, new Vector3(0, .54f, 0), new Vector3(.03f, .03f, .51f), "Brass", false);

            var settings = new SerializedObject(pedestal);
            settings.FindProperty("spot").objectReferenceValue = spot;
            settings.FindProperty("cage").objectReferenceValue = cage.transform;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Lamps(pedestal, lamps);
            SavePrefab(root, PedestalPrefab);
        }

        // A post with fixed compass arms and an arrow on top. North is the vane's +Z. E turns the arrow.
        static void BuildVane()
        {
            var root = new GameObject("Weather vane");
            var vane = root.AddComponent<WeatherVane>();
            var station = root.AddComponent<Station>();
            station.kind = StationKind.Vane;
            // A wide trigger makes the thin post easy to aim at.
            var aim = root.AddComponent<BoxCollider>();
            aim.isTrigger = true;
            aim.center = new Vector3(0, 1.2f, 0);
            aim.size = new Vector3(.8f, 2.4f, .8f);
            Shape("Base", PrimitiveType.Cylinder, root.transform, new Vector3(0, .06f, 0), new Vector3(.56f, .06f, .56f), "Slate");
            Shape("Post", PrimitiveType.Cylinder, root.transform, new Vector3(0, 1.02f, 0), new Vector3(.11f, .96f, .11f), "Brass");
            Shape("North arm", PrimitiveType.Cube, root.transform, new Vector3(0, 1.72f, 0), new Vector3(.04f, .04f, 1f), "Copper", false);
            Shape("East arm", PrimitiveType.Cube, root.transform, new Vector3(0, 1.72f, 0), new Vector3(1f, .04f, .04f), "Copper", false);
            var letter = new Color(.95f, .9f, .78f);
            Label("North", root.transform, new Vector3(0, 1.86f, .5f), Quaternion.Euler(0, 180, 0), "С", .2f, letter);
            Label("East", root.transform, new Vector3(.5f, 1.86f, 0), Quaternion.Euler(0, -90, 0), "В", .2f, letter);
            Label("South", root.transform, new Vector3(0, 1.86f, -.5f), Quaternion.identity, "Ю", .2f, letter);
            Label("West", root.transform, new Vector3(-.5f, 1.86f, 0), Quaternion.Euler(0, 90, 0), "З", .2f, letter);
            Label("Number", root.transform, new Vector3(0, 1.25f, -.075f), Quaternion.identity, "I", .22f, letter);

            var arrow = new GameObject("Arrow").transform;
            arrow.SetParent(root.transform, false);
            arrow.localPosition = new Vector3(0, 2.08f, 0);
            Shape("Shaft", PrimitiveType.Cube, arrow, new Vector3(0, 0, .03f), new Vector3(.05f, .05f, 1.05f), "Oxide", false);
            var head = Shape("Head", PrimitiveType.Cube, arrow, new Vector3(0, 0, .52f), new Vector3(.2f, .05f, .2f), "Burgundy", false);
            head.transform.localRotation = Quaternion.Euler(0, 45, 0);
            Shape("Tail", PrimitiveType.Cube, arrow, new Vector3(0, .1f, -.42f), new Vector3(.03f, .3f, .32f), "Oxide", false);
            Shape("Hub", PrimitiveType.Sphere, arrow, Vector3.zero, Vector3.one * .1f, "Brass", false);

            var settings = new SerializedObject(vane);
            settings.FindProperty("arrow").objectReferenceValue = arrow;
            settings.ApplyModifiedPropertiesWithoutUndo();
            SavePrefab(root, VanePrefab);
        }

        // Floor 1: five plates with chalk signs, two crates and two wall drawings. Only the two plates whose signs
        // are drawn on the walls are real; a crate on any of the three decoys keeps the cage shut.
        static void BuildPlatesPuzzle()
        {
            const string group = "Puzzle1";
            var root = new GameObject("Puzzle 1 plates");
            var signs = new[] { Glyph.Circle, Glyph.Diamond, Glyph.Cross, Glyph.Bars, Glyph.Chevron };
            var spots = new[] { new Vector3(-2.4f, 0, 1.6f), new Vector3(-.8f, 0, 1.6f), new Vector3(.8f, 0, 1.6f),
                new Vector3(2.4f, 0, 1.6f), new Vector3(-2.4f, 0, 0) };
            var plates = new GameObject("Plates").transform;
            plates.SetParent(root.transform, false);
            for (int i = 0; i < spots.Length; i++)
            {
                var instance = Nest(PlatePrefab, plates, spots[i]);
                instance.name = $"Plate {i + 1} ({signs[i]})";
                var plate = Join<PressurePlate>(instance, group);
                plate.Decoy = signs[i] is not (Glyph.Diamond or Glyph.Chevron);
                var sign = new GameObject("Sign").transform;
                sign.SetParent(instance.transform.Find("Top") ?? instance.transform, false);
                sign.localPosition = new Vector3(0, .067f, 0);
                Draw(signs[i], sign, .62f, "Chalk");
            }
            Nest(ReachAssets.CratePrefab, root.transform, new Vector3(-1.2f, .3f, -1.4f)).name = "Crate A";
            Nest(ReachAssets.CratePrefab, root.transform, new Vector3(1.2f, .3f, -1.4f)).name = "Crate B";

            // The drawings stand on posts until they are moved onto the walls of the room.
            var hints = new GameObject("Wall drawings").transform;
            hints.SetParent(root.transform, false);
            foreach (var (glyph, x, yaw) in new[] { (Glyph.Diamond, -4.2f, -90f), (Glyph.Chevron, 4.2f, 90f) })
            {
                var drawing = new GameObject("Drawing " + glyph).transform;
                drawing.SetParent(hints, false);
                drawing.SetLocalPositionAndRotation(new Vector3(x, 0, 1.2f), Quaternion.Euler(0, yaw, 0));
                Shape(DrawingPost, PrimitiveType.Cube, drawing, new Vector3(0, .55f, .1f), new Vector3(.12f, 1.1f, .12f), "Pine");
                Shape("Slab", PrimitiveType.Cube, drawing, new Vector3(0, 1.6f, .06f), new Vector3(1.3f, 1.2f, .1f), "Slate");
                var face = new GameObject("Sign").transform;
                face.SetParent(drawing, false);
                face.SetLocalPositionAndRotation(new Vector3(0, 1.6f, 0), Quaternion.LookRotation(Vector3.up, Vector3.back));
                Draw(glyph, face, .95f, "Chalk");
            }

            var pedestal = Join<PuzzlePedestal>(Nest(PedestalPrefab, root.transform, new Vector3(0, 0, 3.6f)), group);
            pedestal.PlatesNeeded = -1;
            Save(root, PlatesPuzzle);
        }

        // Floor 2: a raised bank, two islands across a chasm and a bridge that turns on its pivot between them.
        // The lever swings the bridge from the north island to the west one and back. Both crates must reach the
        // plates on the islands. A cat that falls into the chasm comes back to where it stood; a crate returns to
        // its start. The whole puzzle with its chasm fits a room of 11 by 11 metres entered at the foot of the ramp.
        static void BuildBridgePuzzle()
        {
            const string group = "Puzzle2";
            const float h = BankHeight, reach = 3.7f, island = 3.4f, far = 5.2f, east = 3.8f, south = -2.2f, run = 2.5f;
            // The chasm reaches this far past the islands and the bank, so a crate pushed off any edge falls into it.
            const float margin = 1.6f;
            var root = new GameObject("Puzzle 2 bridge");
            var ground = new GameObject("Banks").transform;
            ground.SetParent(root.transform, false);
            // The bank wraps the pivot square from the east and the south.
            Block("East bank", ground, new Vector3(.92f, 0, south), new Vector3(east, h, .9f), "Mica");
            Block("South bank", ground, new Vector3(-.9f, 0, south), new Vector3(.92f, h, -.92f), "Mica");
            Block("North island", ground, new Vector3(-1.4f, 0, island), new Vector3(1.4f, h, far), "Mica");
            Block("West island", ground, new Vector3(-far, 0, -1.4f), new Vector3(-island, h, 1.4f), "Mica");
            var ramp = Shape("Ramp", PrimitiveType.Cube, ground, Vector3.zero, new Vector3(east - .92f, .2f, run + .4f), "Mica");
            float slope = Mathf.Atan2(h, run) * Mathf.Rad2Deg;
            ramp.transform.localRotation = Quaternion.Euler(-slope, 0, 0);
            ramp.transform.localPosition = new Vector3((east + .92f) * .5f, h * .5f, south - run * .5f) - ramp.transform.localRotation * Vector3.up * .1f;

            // The chasm is every bit of floor round the banks except the strip in front of the ramp: three pits
            // and the dark floor under them.
            var chasm = new GameObject("Chasm").transform;
            chasm.SetParent(root.transform, false);
            var pits = new[]
            {
                (new Vector2(-far - margin, south - run), new Vector2(.92f, far + margin)),
                (new Vector2(.92f, south), new Vector2(east, far + margin)),
                (new Vector2(east, south - run), new Vector2(east + margin, far + margin)),
            };
            for (int i = 0; i < pits.Length; i++)
            {
                var (min, max) = pits[i];
                Vector3 centre = new Vector3((min.x + max.x) * .5f, 0, (min.y + max.y) * .5f), size = new Vector3(max.x - min.x, 0, max.y - min.y);
                Shape("Chasm floor " + (i + 1), PrimitiveType.Cube, ground, centre + Vector3.up * .004f, size + Vector3.up * .008f, "Ink", false);
                var part = new GameObject("Pit " + (i + 1));
                part.layer = 2;
                part.transform.SetParent(chasm, false);
                var pit = part.AddComponent<BoxCollider>();
                pit.isTrigger = true;
                pit.center = centre + Vector3.up * (h - .35f - .5f) * .5f;
                pit.size = size + Vector3.up * (h - .35f + .5f);
                part.AddComponent<PuzzlePit>();
            }

            var walls = new GameObject(RoomWalls).transform;
            walls.SetParent(root.transform, false);
            const float wall = 2.6f + h, t = .3f;
            float west = -far - margin, north = far + margin, wide = east + margin, front = south - run - 1.4f;
            Block("North wall", walls, new Vector3(west - t, 0, north), new Vector3(wide + t, wall, north + t), "Chalk");
            Block("West wall", walls, new Vector3(west - t, 0, front - t), new Vector3(west, wall, north), "Chalk");
            Block("East wall", walls, new Vector3(wide, 0, front - t), new Vector3(wide + t, wall, north), "Chalk");
            Block("South wall", walls, new Vector3(west, 0, front - t), new Vector3(.92f, wall, front), "Chalk");

            var bridgeRoot = new GameObject("Bridge");
            bridgeRoot.transform.SetParent(root.transform, false);
            bridgeRoot.transform.localPosition = new Vector3(0, h, 0);
            var bridge = bridgeRoot.AddComponent<PuzzleBridge>();
            bridge.Group = group;
            var deck = new GameObject("Deck");
            deck.transform.SetParent(bridgeRoot.transform, false);
            var body = deck.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            Shape("Turntable", PrimitiveType.Cube, deck.transform, new Vector3(0, -.1f, 0), new Vector3(1.8f, .2f, 1.8f), "Brass");
            float length = reach - .9f;
            Shape("Planks", PrimitiveType.Cube, deck.transform, new Vector3(0, -.1f, .9f + length * .5f), new Vector3(1.8f, .2f, length), "Pine");
            foreach (float x in new[] { -.87f, .87f })
                Shape("Rail", PrimitiveType.Cube, deck.transform, new Vector3(x, .07f, .9f + length * .5f), new Vector3(.06f, .14f, length), "Oxide");
            for (float z = 1.2f; z < reach - .2f; z += .55f)
                Shape("Slat", PrimitiveType.Cube, deck.transform, new Vector3(0, .003f, z), new Vector3(1.6f, .008f, .12f), "Leather", false);
            var settings = new SerializedObject(bridge);
            settings.FindProperty("deck").objectReferenceValue = deck.transform;
            settings.ApplyModifiedPropertiesWithoutUndo();

            var lever = Nest(LeverPrefab, root.transform, new Vector3(3.1f, h, .45f), 180f);
            lever.name = "Bridge lever";
            Join<PuzzleLever>(lever, group);
            float plates = (island + far) * .5f;
            Join<PressurePlate>(Nest(PlatePrefab, root.transform, new Vector3(0, h, plates)), group).name = "North plate";
            Join<PressurePlate>(Nest(PlatePrefab, root.transform, new Vector3(-plates, h, 0)), group).name = "West plate";
            Nest(ReachAssets.CratePrefab, root.transform, new Vector3(1.7f, h + .3f, -.3f)).name = "Crate A";
            Nest(ReachAssets.CratePrefab, root.transform, new Vector3(0, h + .3f, -1.6f)).name = "Crate B";
            var pedestal = Join<PuzzlePedestal>(Nest(PedestalPrefab, root.transform, new Vector3(3f, h, -1.5f)), group);
            pedestal.PlatesNeeded = -1;
            pedestal.LeversNeeded = 0;
            Save(root, BridgePuzzle);
        }

        // Floor 3: a field of identical tiles. The crate waits west of the first route cell and must be dragged
        // to the plate through the route cells in order; off the route it vanishes and returns to the start. The
        // sheet beside the field draws the route, and the pedestal stands past its far corner.
        static void BuildRoutePuzzle()
        {
            const string group = "Puzzle3";
            const int columns = 4, rows = 6;
            const float tile = 1.3f, width = columns * tile, depth = rows * tile, wall = 2.6f, t = .2f;
            var root = new GameObject("Puzzle 3 route");
            var puzzle = root.AddComponent<CrateRoute>();
            var field = new GameObject("Field").transform;
            field.SetParent(root.transform, false);
            field.localPosition = new Vector3(0, 1f, depth * .5f);
            field.localScale = new Vector3(width, 2f, depth);
            var tiles = new GameObject("Tiles").transform;
            tiles.SetParent(root.transform, false);
            Vector3 Cell(int column, int row) => new Vector3((column + .5f) * tile - width * .5f, 0, (row + .5f) * tile);
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                    Shape($"Tile {column},{row}", PrimitiveType.Cube, tiles, Cell(column, row) + Vector3.up * .006f,
                        new Vector3(tile - .05f, .012f, tile - .05f), "Mica", false);
            var route = new GameObject("Route").transform;
            route.SetParent(root.transform, false);
            var path = new[] { (0, 0), (0, 1), (1, 1), (2, 1), (2, 2), (2, 3), (1, 3), (1, 4), (1, 5), (2, 5) };
            for (int i = 0; i < path.Length; i++)
            {
                var cell = new GameObject($"Cell {i + 1:00}").transform;
                cell.SetParent(route, false);
                cell.localPosition = Cell(path[i].Item1, path[i].Item2);
                cell.localScale = new Vector3(tile, 1f, tile);
            }
            var links = new SerializedObject(puzzle);
            links.FindProperty("field").objectReferenceValue = field;
            links.FindProperty("route").objectReferenceValue = route;
            links.ApplyModifiedPropertiesWithoutUndo();

            var end = Cell(path[^1].Item1, path[^1].Item2);
            Join<PressurePlate>(Nest(PlatePrefab, root.transform, end), group).name = "Goal plate";
            // The crate enters the first cell from its west side.
            var start = new Vector3(-width * .5f - 1.2f, 0, Cell(path[0].Item1, path[0].Item2).z);
            Nest(ReachAssets.CratePrefab, root.transform, start + Vector3.up * .3f).name = "Crate";
            Shape("Start mark", PrimitiveType.Cube, root.transform, start + Vector3.up * .004f, new Vector3(1f, .008f, 1f), "Brass", false);

            var walls = new GameObject(RoomWalls).transform;
            walls.SetParent(root.transform, false);
            float west = -width * .5f - 2.4f, eastEdge = width * .5f + 2.4f, back = depth + 1.2f, front = -1.2f;
            Block("West wall", walls, new Vector3(west - t, 0, front - t), new Vector3(west, wall, back + t), "Chalk");
            Block("East wall", walls, new Vector3(eastEdge, 0, front - t), new Vector3(eastEdge + t, wall, back + t), "Chalk");
            Block("North wall", walls, new Vector3(west, 0, back), new Vector3(eastEdge, wall, back + t), "Chalk");
            Block("South wall", walls, new Vector3(west + 2f, 0, front - t), new Vector3(eastEdge, wall, front), "Chalk");

            // The sheet faces south, so its top is the north of the field for a reader looking at it.
            var lectern = Board("Route sheet", root.transform, new Vector3(start.x - .1f, 0, 5f), 0f, new Vector2(.5f, .75f), 1.15f);
            var sheet = lectern.Find("Paper").gameObject.AddComponent<RouteSketch>();
            var sketch = new SerializedObject(sheet);
            sketch.FindProperty("puzzle").objectReferenceValue = puzzle;
            sketch.ApplyModifiedPropertiesWithoutUndo();

            var pedestal = Join<PuzzlePedestal>(Nest(PedestalPrefab, root.transform, new Vector3(width * .5f + 1.3f, 0, end.z)), group);
            pedestal.PlatesNeeded = -1;
            Save(root, RoutePuzzle);
        }

        // Floor 4: three weather vanes in a row, a compass on the floor and the riddle on a board. The vanes count
        // from the west; the answers are north, east and west.
        static void BuildVanesPuzzle()
        {
            const string group = "Puzzle4";
            var root = new GameObject("Puzzle 4 vanes");
            var answers = new[] { Compass.North, Compass.East, Compass.West };
            var numbers = new[] { "I", "II", "III" };
            for (int i = 0; i < 3; i++)
            {
                var instance = Nest(VanePrefab, root.transform, new Vector3((i - 1) * 2.2f, 0, 2f));
                instance.name = "Weather vane " + numbers[i];
                var vane = Join<WeatherVane>(instance, group);
                vane.Answer = answers[i];
                var number = instance.transform.Find("Number").GetComponent<TextMesh>();
                number.text = numbers[i];
            }

            // The compass: a disc with a needle whose red half points north (+Z), and the four letters.
            var rose = new GameObject("Compass").transform;
            rose.SetParent(root.transform, false);
            Shape("Disc", PrimitiveType.Cylinder, rose, new Vector3(0, .005f, 0), new Vector3(2.2f, .005f, 2.2f), "Slate", false);
            Shape("Ring", PrimitiveType.Cylinder, rose, new Vector3(0, .008f, 0), new Vector3(2f, .004f, 2f), "Brass", false);
            Shape("Inner disc", PrimitiveType.Cylinder, rose, new Vector3(0, .01f, 0), new Vector3(1.86f, .004f, 1.86f), "Slate", false);
            Shape("North needle", PrimitiveType.Cube, rose, new Vector3(0, .014f, .35f), new Vector3(.16f, .006f, .7f), "Burgundy", false);
            Shape("South needle", PrimitiveType.Cube, rose, new Vector3(0, .014f, -.35f), new Vector3(.16f, .006f, .7f), "Chalk", false);
            var flat = Quaternion.Euler(90, 0, 0);
            var ink = new Color(.95f, .9f, .78f);
            Label("North", rose, new Vector3(0, .02f, .82f), flat, "С", .22f, ink);
            Label("East", rose, new Vector3(.82f, .02f, 0), flat, "В", .22f, ink);
            Label("South", rose, new Vector3(0, .02f, -.82f), flat, "Ю", .22f, ink);
            Label("West", rose, new Vector3(-.82f, .02f, 0), flat, "З", .22f, ink);

            var riddle = Board("Riddle", root.transform, new Vector3(-3.4f, 0, 1f), -90f, new Vector2(1.3f, .8f), 1.35f);
            Label("Text", riddle, new Vector3(-.58f, 1.35f + .33f, -.01f), Quaternion.identity,
                "Первый глядит туда, где замерзает\nстрелка и молчат ветра.\n\n" +
                "Второй повернут к краю, откуда\nв мир впервые приходит тень.\n\n" +
                "Третий смотрит следом за днём,\nкогда камни остывают.",
                .07f, new Color(.07f, .045f, .03f), TextAnchor.UpperLeft);

            var pedestal = Join<PuzzlePedestal>(Nest(PedestalPrefab, root.transform, new Vector3(0, 0, 5.2f)), group);
            pedestal.PlatesNeeded = 0;
            pedestal.VanesNeeded = -1;
            Save(root, VanesPuzzle);
        }
    }
}
