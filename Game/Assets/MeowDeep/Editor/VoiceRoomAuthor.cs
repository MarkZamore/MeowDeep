using System;
using System.IO;
using System.Linq;
using Meowdeep.LevelAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static MeowDeep.EditorTools.JamAssets;

namespace MeowDeep.EditorTools
{
    // The speech test room opened by "Проверка голоса" in the main menu. The hall (x -6..6, z -5..5) holds
    // the floor gate in its north wall, a lamp with a VoiceSwitch, and a puzzle lever with a puzzle door in
    // the south wall that opens by voice once the lever is on. A floor door in the east partition leads to
    // the guard room (x 6..14), where a blind guard patrols and walks towards loud speech. An arch in the west wall
    // leads to the altar room (x -20..-6) with a copy of the altar of the fifth floor for practising its ritual. The
    // altar stands far enough from the hall that it does not hear the cats there.
    public static class VoiceRoomAuthor
    {
        const string Menu = "MeowDeep/Build voice test room";
        const float Height = 4f, HallEast = 6f, RoomEast = 14f, West = -6f, North = 5f, South = -5f;
        const float AltarWest = -20f, AltarX = -13.5f, ArchGap = 2.4f, ArchLintel = 3f;
        const float PuzzleX = 3f, PuzzleGap = 2f, PuzzleLintel = 2.84f, NicheDepth = 2.4f;
        const string PuzzleGroup = "Voice";

        [MenuItem(Menu, true)]
        static bool CanBuild() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Menu)]
        public static void BuildScene()
        {
            if (!CanBuild()) throw new InvalidOperationException("Завершите Play Mode перед сборкой сцены.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Build();
            if (!EditorSceneManager.SaveScene(scene, JamProject.ScenePath(VoiceRoom.Scene)))
                throw new IOException("Could not save " + VoiceRoom.Scene);
            JamProject.ApplySceneList();
            AssetDatabase.SaveAssets();
        }

        internal static void Build()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.075f, .08f, .085f);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            var root = new GameObject("Voice room");
            var map = root.AddComponent<WorldMap>();
            map.floor = 0;
            root.AddComponent<VoiceRoom>();
            var group = root.transform;

            float width = RoomEast - West, depth = North - South, middle = (RoomEast + West) / 2;
            Shape("Floor", PrimitiveType.Cube, group, new Vector3(middle, -.2f, 0), new Vector3(width + .4f, .4f, depth + .4f), "Slate");
            Shape("Ceiling", PrimitiveType.Cube, group, new Vector3(middle, Height + .2f, 0), new Vector3(width + .4f, .4f, depth + .4f), "Ink");
            Opening(group, "South wall", new Vector3(West - .2f, 0, South), new Vector3(RoomEast + .2f, 0, South),
                PuzzleX - middle, PuzzleGap, PuzzleLintel);
            Opening(group, "West wall", new Vector3(West - .2f, 0, South), new Vector3(West - .2f, 0, North), 0, ArchGap, ArchLintel);
            Wall("East wall", group, new Vector3(RoomEast + .1f, Height / 2, 0), new Vector3(.2f, Height, depth));
            Wall("Guard room north wall", group, new Vector3((HallEast + RoomEast) / 2, Height / 2, North + .1f), new Vector3(RoomEast - HallEast, Height, .2f));

            var art = Place("Assets/MeowdeepLocations/Prefabs/Floor01.prefab", new Vector3(0, -50, 0));
            try
            {
                foreach (var surface in art.GetComponentsInChildren<Unity.AI.Navigation.NavMeshSurface>()) surface.enabled = false;
                // The floor door stands in the partition between the hall and the guard room.
                var door = Fixture(art, "door", group, new Vector3(HallEast, 0, 0), false, out float doorWidth, out float doorHeight);
                Opening(group, "Partition", new Vector3(HallEast, 0, South), new Vector3(HallEast, 0, North), 0, doorWidth, doorHeight);
                // The floor gate closes an alcove in the north wall of the hall.
                var gate = Fixture(art, "locked_gate", group, new Vector3(0, 0, North), true, out float gateWidth, out float gateHeight);
                Opening(group, "Hall north wall", new Vector3(West, 0, North), new Vector3(HallEast, 0, North), 0, gateWidth, gateHeight);
                Alcove(group, gateWidth);
                Inscription(group, new Vector3(HallEast - .12f, doorHeight + .45f, 0), Quaternion.Euler(0, 90, 0), "СТРАЖ");
                Inscription(group, new Vector3(0, gateHeight + .45f, North - .12f), Quaternion.identity, "РЕШЁТКА");
                Fit(door, false);
                Fit(gate, true);
            }
            finally { Object.DestroyImmediate(art); }

            Lamp(group);
            Puzzle(group);
            Altar(group, map);
            var fill = JamProject.Lamp("Hall fill", LightType.Point, new Vector3(-4.6f, 3.4f, -3.6f), new Color(.62f, .7f, .86f), 1.3f, 13f);
            fill.transform.SetParent(group, true);
            var guardLight = JamProject.Lamp("Guard room light", LightType.Point, new Vector3(10, 3.4f, 0), new Color(.55f, .85f, .62f), 2.6f, 11f);
            guardLight.transform.SetParent(group, true);
            Inscription(group, new Vector3(-2, 2.7f, South + .12f), Quaternion.Euler(0, 180, 0), "ПРОВЕРКА ГОЛОСА");

            map.spawns = new Vector3[6];
            for (int i = 0; i < 6; i++) map.spawns[i] = new Vector3(-4.2f + i / 3 * 1.2f, .05f, -1.2f + i % 3 * 1.2f);
            map.patrol = new[] { new Vector3(8.5f, .05f, -3), new Vector3(12, .05f, -3), new Vector3(12, .05f, 3), new Vector3(8.5f, .05f, 3) };
            map.enemySpawns = map.patrol;
            map.enemy = new Vector3(11, .05f, 1.5f);
            WorldAuthor.Bake(root, VoiceRoom.Scene);
            var camera = JamProject.CameraAt(map.spawns[0] + Vector3.up * 1.1f, new Vector3(HallEast, 1.2f, 0));
            GameplayLighting.Configure(group, camera, ambientMultiplier: GameplayLighting.VoiceRoomAmbientMultiplier);
            GameplayLighting.ConfigurePointLights(group);
        }

        // West of the hall, through an arch: the altar of the fifth floor, always awake, waiting for "старт".
        static void Altar(Transform group, WorldMap map)
        {
            float length = West - AltarWest, middle = (West + AltarWest) / 2, depth = North - South;
            // The floor and ceiling meet those of the hall under its west wall; the side walls close the corners.
            Shape("Altar room floor", PrimitiveType.Cube, group, new Vector3(middle - .2f, -.2f, 0), new Vector3(length, .4f, depth + .4f), "Slate");
            Shape("Altar room ceiling", PrimitiveType.Cube, group, new Vector3(middle - .2f, Height + .2f, 0), new Vector3(length, .4f, depth + .4f), "Ink");
            Wall("Altar room west wall", group, new Vector3(AltarWest - .1f, Height / 2, 0), new Vector3(.2f, Height, depth));
            Wall("Altar room north wall", group, new Vector3(middle - .1f, Height / 2, North + .1f), new Vector3(length + .2f, Height, .2f));
            Wall("Altar room south wall", group, new Vector3(middle - .1f, Height / 2, South - .1f), new Vector3(length + .2f, Height, .2f));
            var ritual = AltarAssets.CopyAltar(group, new Vector3(AltarX, 0, 0));
            map.key = ritual.ArtifactSpot;
            foreach (float z in new[] { -3.6f, 3.6f })
            {
                var light = JamProject.Lamp("Altar room light", LightType.Point, new Vector3(AltarX, 3.4f, z), new Color(1f, .74f, .5f), 1.6f, 8f);
                light.transform.SetParent(group, true);
            }
            Inscription(group, new Vector3(West + .12f, ArchLintel + .45f, 0), Quaternion.Euler(0, -90, 0), "АЛТАРЬ");
        }

        // A lever in the hall and, in the south wall, a puzzle door that needs the lever on and then "открой".
        static void Puzzle(Transform group)
        {
            PuzzleAssets.EnsurePrefabs();
            float back = South - NicheDepth, half = PuzzleGap / 2;
            Shape("Niche floor", PrimitiveType.Cube, group, new Vector3(PuzzleX, -.2f, South - NicheDepth / 2), new Vector3(PuzzleGap + .4f, .4f, NicheDepth + .4f), "Slate");
            Shape("Niche ceiling", PrimitiveType.Cube, group, new Vector3(PuzzleX, Height + .2f, South - NicheDepth / 2), new Vector3(PuzzleGap + .4f, .4f, NicheDepth + .4f), "Ink");
            Wall("Niche back", group, new Vector3(PuzzleX, Height / 2, back - .1f), new Vector3(PuzzleGap + .4f, Height, .2f));
            Wall("Niche west", group, new Vector3(PuzzleX - half - .1f, Height / 2, South - NicheDepth / 2), new Vector3(.2f, Height, NicheDepth));
            Wall("Niche east", group, new Vector3(PuzzleX + half + .1f, Height / 2, South - NicheDepth / 2), new Vector3(.2f, Height, NicheDepth));
            Shape("Niche plinth", PrimitiveType.Cube, group, new Vector3(PuzzleX, .35f, back + .6f), new Vector3(.8f, .7f, .8f), "Brass");
            Shape("Niche crystal", PrimitiveType.Sphere, group, new Vector3(PuzzleX, .95f, back + .6f), Vector3.one * .36f, "Glass", false);
            var glow = JamProject.Lamp("Niche glow", LightType.Point, new Vector3(PuzzleX, 1.5f, back + .8f), new Color(1f, .78f, .45f), 2.2f, 4.5f);
            glow.transform.SetParent(group, true);

            var lever = Place(PuzzleAssets.LeverPrefab, new Vector3(1f, 0, South + 1.7f), group);
            lever.name = "Voice lever";
            Configure(lever.GetComponent<PuzzleLever>(), settings => settings.FindProperty("voiceWord").intValue = (int)VoiceCommand.Pull);
            var door = Place(PuzzleAssets.DoorPrefab, new Vector3(PuzzleX, 0, South), group);
            door.name = "Voice puzzle door";
            Configure(door.GetComponent<PuzzleDoor>(), settings =>
            {
                settings.FindProperty("platesNeeded").intValue = 0;
                settings.FindProperty("leversNeeded").intValue = 1;
                settings.FindProperty("voiceWord").intValue = (int)VoiceCommand.Open;
            });
            Inscription(group, new Vector3(PuzzleX, 3.3f, South + .12f), Quaternion.Euler(0, 180, 0), "РЫЧАГ + ОТКРОЙ");
        }

        static void Configure(Mechanism part, Action<SerializedObject> more)
        {
            var settings = new SerializedObject(part);
            settings.FindProperty("group").stringValue = PuzzleGroup;
            more(settings);
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Wall(string name, Transform group, Vector3 centre, Vector3 size) =>
            Shape(name, PrimitiveType.Cube, group, centre, size, "Chalk");

        // A straight wall from a to b with a doorway of the given width and height centred at offset from the middle.
        static void Opening(Transform group, string name, Vector3 a, Vector3 b, float offset, float gap, float lintel)
        {
            Vector3 along = (b - a).normalized;
            float length = Vector3.Distance(a, b), half = length / 2;
            bool alongX = Mathf.Abs(along.x) > .5f;
            Vector3 middle = (a + b) / 2 + along * offset;
            float left = half + offset - gap / 2, right = half - offset - gap / 2;
            Vector3 Size(float run, float tall) => alongX ? new Vector3(run, tall, .2f) : new Vector3(.2f, tall, run);
            Vector3 thickness = alongX ? new Vector3(0, 0, .1f) * Mathf.Sign(a.z) : new Vector3(.1f, 0, 0);
            if (left > .01f) Wall(name + " A", group, a + along * (left / 2) + Vector3.up * Height / 2 + thickness, Size(left, Height));
            if (right > .01f) Wall(name + " B", group, b - along * (right / 2) + Vector3.up * Height / 2 + thickness, Size(right, Height));
            float above = Height - lintel;
            if (above > .01f) Wall(name + " lintel", group, middle + Vector3.up * (lintel + above / 2) + thickness, Size(gap, above));
        }

        static void Alcove(Transform group, float gap)
        {
            const float back = 2.4f;
            float half = gap / 2 + .1f;
            Wall("Alcove back", group, new Vector3(0, Height / 2, North + back + .1f), new Vector3(gap + .4f, Height, .2f));
            Wall("Alcove west", group, new Vector3(-half - .1f, Height / 2, North + back / 2 + .1f), new Vector3(.2f, Height, back));
            Wall("Alcove east", group, new Vector3(half + .1f, Height / 2, North + back / 2 + .1f), new Vector3(.2f, Height, back));
            Shape("Alcove plinth", PrimitiveType.Cube, group, new Vector3(0, .35f, North + back - .5f), new Vector3(.8f, .7f, .8f), "Brass");
            Shape("Alcove crystal", PrimitiveType.Sphere, group, new Vector3(0, .95f, North + back - .5f), Vector3.one * .36f, "Glass", false);
            var glow = JamProject.Lamp("Alcove glow", LightType.Point, new Vector3(0, 1.4f, North + back - .7f), new Color(.5f, .82f, 1f), 2.2f, 4.5f);
            glow.transform.SetParent(group, true);
        }

        // Copies a door or gate fixture out of the first artist floor, turned so its leaf spans the requested axis
        // and standing on the floor at bottomCentre. The copy keeps the artist mesh, colliders and LocationMotion.
        static GameObject Fixture(GameObject art, string role, Transform group, Vector3 bottomCentre, bool spanX,
            out float span, out float height)
        {
            var anchor = art.GetComponent<DungeonFloor>().anchors.Where(a => a && a.role == role)
                .OrderBy(a => a.id, StringComparer.Ordinal).FirstOrDefault()
                ?? throw new InvalidOperationException("Floor01 has no " + role);
            var copy = Object.Instantiate(anchor.gameObject, group, true);
            copy.name = role == "door" ? "Floor door" : "Floor gate";
            var bounds = Extent(copy);
            if (bounds.size.x >= bounds.size.z != spanX)
            {
                copy.transform.RotateAround(bounds.center, Vector3.up, 90);
                bounds = Extent(copy);
            }
            copy.transform.position += bottomCentre - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            bounds = Extent(copy);
            span = (spanX ? bounds.size.x : bounds.size.z) + .04f;
            height = Mathf.Min(bounds.size.y + .02f, Height - .2f);
            return copy;
        }

        static Bounds Extent(GameObject target)
        {
            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException(target.name + " has no visible mesh.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        // The same wiring ArtistFloors gives doors and gates on the floors.
        static void Fit(GameObject fixture, bool gate)
        {
            var station = fixture.AddComponent<Station>();
            station.kind = gate ? StationKind.Gate : StationKind.Door;
            station.index = 0;
            var leaf = fixture.AddComponent<FloorDoor>();
            leaf.gate = gate;
            leaf.index = 0;
            leaf.motion = fixture.GetComponentInChildren<LocationMotion>() ?? throw new InvalidOperationException(fixture.name + " has no LocationMotion.");
            leaf.leaf = fixture.GetComponentInChildren<Collider>() ?? throw new InvalidOperationException(fixture.name + " has no collider.");
            foreach (var obstacle in fixture.GetComponentsInChildren<NavMeshObstacle>()) obstacle.enabled = gate;
        }

        static void Lamp(Transform group)
        {
            var lamp = new GameObject("Voice lamp");
            lamp.transform.SetParent(group, false);
            lamp.transform.localPosition = new Vector3(0, 3.4f, 0);
            Shape("Lamp cord", PrimitiveType.Cylinder, lamp.transform, new Vector3(0, .32f, 0), new Vector3(.03f, .3f, .03f), "Ink", false);
            Shape("Lamp shade", PrimitiveType.Cylinder, lamp.transform, new Vector3(0, .02f, 0), new Vector3(.62f, .08f, .62f), "Brass", false);
            var bulb = Shape("Lamp bulb", PrimitiveType.Sphere, lamp.transform, new Vector3(0, -.12f, 0), Vector3.one * .24f, "Glass", false);
            var light = JamProject.Lamp("Lamp light", LightType.Point, lamp.transform.position + Vector3.down * .3f, new Color(1f, .82f, .58f), 7f, 13f);
            light.transform.SetParent(lamp.transform, true);
            light.shadows = LightShadows.Soft;
            var voice = lamp.AddComponent<VoiceSwitch>();
            voice.index = 0;
            voice.startsOn = true;
            voice.onCommand = VoiceCommand.Light;
            voice.offCommand = VoiceCommand.Dark;
            voice.lights = new[] { light };
            voice.glowWhenOn = new[] { bulb.GetComponent<Renderer>() };
        }

        static void Inscription(Transform group, Vector3 at, Quaternion facing, string value)
        {
            var go = new GameObject(value);
            go.transform.SetParent(group, false);
            go.transform.SetPositionAndRotation(at, facing);
            var label = go.AddComponent<TextMesh>();
            label.font = GameTypography.Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.text = value;
            label.fontSize = 80;
            label.characterSize = .06f;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.color = new Color(.86f, .8f, .68f);
        }
    }
}
