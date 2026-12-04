#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep.Tests
{
    // The four floor puzzle prefabs as saved, solved on a test floor far from the map: the artifact pedestal opens
    // only once its puzzle is solved.
    public sealed class FloorPuzzleTests
    {
        const float Step = .02f;
        // The banks and islands of the bridge puzzle stand this high.
        const float PuzzleAssetsHeight = 1f;
        static readonly Vector3 Field = new Vector3(900, 140, -900);
        readonly List<Object> created = new List<Object>();
        WorldState state;
        WorldMap map, previousMap;
        SimulationMode savedMode;

        [SetUp]
        public void Prepare()
        {
            previousMap = WorldMap.Current;
            savedMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            map = Make(new GameObject("Puzzle floor")).AddComponent<WorldMap>();
            map.floor = 1;
            var floor = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = Field + Vector3.down * .1f;
            floor.transform.localScale = new Vector3(40, .2f, 40);
            state = new WorldState();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Restore()
        {
            Physics.simulationMode = savedMode;
            foreach (var item in created) if (item) Object.DestroyImmediate(item);
            created.Clear();
            if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
        }

        T Make<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }

        static Scene Here => SceneManager.GetActiveScene();

        GameObject Puzzle(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.NotNull(asset, path + " is missing. Run MeowDeep/Create missing puzzle prefabs.");
            var puzzle = Make(Object.Instantiate(asset, Field, Quaternion.identity));
            Physics.SyncTransforms();
            Mechanism.Collect(Here, out state.values);
            return puzzle;
        }

        void Tick(int ticks, GameObject puzzle)
        {
            var pedestals = puzzle.GetComponentsInChildren<PuzzlePedestal>();
            var bridges = puzzle.GetComponentsInChildren<PuzzleBridge>();
            for (int i = 0; i < ticks; i++)
            {
                Mechanism.Simulate(state, Here, Step);
                foreach (var pedestal in pedestals) pedestal.Step(Step);
                foreach (var bridge in bridges) bridge.Step(Step);
                Physics.Simulate(Step);
            }
        }

        static void Move(PhysicsProp crate, Vector3 to)
        {
            crate.Body.position = to;
            crate.Body.linearVelocity = crate.Body.angularVelocity = Vector3.zero;
            crate.transform.position = to;
            Physics.SyncTransforms();
        }

        static Vector3 OnPlate(PressurePlate plate) => plate.transform.position + Vector3.up * .37f;

        static PhysicsProp[] Crates(GameObject puzzle) => puzzle.GetComponentsInChildren<PhysicsProp>().Where(p => p.Loose).ToArray();

        // The relic of the test floor as the host creates it: resting at its home.
        Relic RelicAtHome() => new Relic { id = 1, active = true, position = Expedition.Home(map, 1) };

        [Test]
        public void TwoCratesOnTheRealPlatesOpenThePedestalAndADecoyKeepsItShut()
        {
            var puzzle = Puzzle("Assets/Environment/Puzzles/Floor1Plates.prefab");
            var pedestal = puzzle.GetComponentInChildren<PuzzlePedestal>();
            var plates = puzzle.GetComponentsInChildren<PressurePlate>();
            var real = plates.Where(p => !p.Decoy).ToArray();
            var decoys = plates.Where(p => p.Decoy).ToArray();
            var crates = Crates(puzzle);
            Assert.AreEqual(2, real.Length, "Two plates are the answer.");
            Assert.AreEqual(3, decoys.Length, "Three plates are decoys.");
            Assert.AreEqual(2, crates.Length, "The puzzle brings two crates.");
            Assert.That(Vector3.Distance(Expedition.Home(map, 1), pedestal.Spot), Is.LessThan(.001f),
                "The floor's artifact starts on the pedestal of the puzzle.");
            var relic = RelicAtHome();
            Assert.True(PuzzlePedestal.Locks(relic), "The caged artifact cannot be taken yet.");

            Move(crates[0], OnPlate(real[0]));
            Move(crates[1], OnPlate(decoys[0]));
            Tick(25, puzzle);
            Assert.True(real[0].Active && decoys[0].Active, "Both crates press their plates.");
            Assert.False(pedestal.Active, "A crate on a decoy does not solve the puzzle.");

            Move(crates[1], OnPlate(real[1]));
            Tick(25, puzzle);
            Assert.True(pedestal.Active, "Both real plates open the pedestal.");
            Assert.False(PuzzlePedestal.Locks(relic), "The artifact can be taken now.");
            var shield = pedestal.Cage.GetComponent<Collider>();
            Tick(90, puzzle);
            Assert.That(pedestal.Progress, Is.EqualTo(1f));
            Assert.That(shield.bounds.max.y, Is.LessThan(relic.position.y - .2f), "The cage has sunk below the artifact.");

            Move(crates[0], Field + new Vector3(-1, .31f, -3));
            Tick(30, puzzle);
            Assert.True(pedestal.Active, "Taking a crate off does not lock the artifact again.");
        }

        [Test]
        public void TheLeverTurnsAClearBridgeToTheOtherIslandAndBothPlatesOpenThePedestal()
        {
            var puzzle = Puzzle("Assets/Environment/Puzzles/Floor2Bridge.prefab");
            var bridge = puzzle.GetComponentInChildren<PuzzleBridge>();
            var lever = puzzle.GetComponentInChildren<PuzzleLever>();
            var pedestal = puzzle.GetComponentInChildren<PuzzlePedestal>();
            var plates = puzzle.GetComponentsInChildren<PressurePlate>();
            var crates = Crates(puzzle);
            Assert.AreEqual(2, plates.Length);
            Assert.AreEqual(2, crates.Length);
            Tick(10, puzzle);
            Assert.That(Vector3.Angle(bridge.Deck.forward, puzzle.transform.forward), Is.LessThan(1f), "The bridge starts towards the north island.");

            // A crate left on the planks holds the bridge even with the lever thrown.
            Move(crates[1], bridge.Deck.TransformPoint(new Vector3(0, .31f, 3f)));
            lever.Obey(state, VoiceCommand.Pull, null);
            Tick(60, puzzle);
            Assert.True(lever.Active, "The lever was thrown.");
            Assert.False(bridge.Active, "The bridge waits while a crate stands on it.");
            Move(crates[1], puzzle.transform.TransformPoint(new Vector3(0, PuzzleAssetsHeight + .31f, -1.6f)));
            Tick(5, puzzle);
            Assert.True(bridge.Active, "A clear bridge turns.");
            Tick(150, puzzle);
            Assert.That(bridge.Progress, Is.EqualTo(1f));
            Assert.That(Vector3.Angle(bridge.Deck.forward, -puzzle.transform.right), Is.LessThan(1f), "The bridge now reaches the west island.");

            // The chasm sends cats and crates back but does not kill.
            var chasm = puzzle.transform.TransformPoint(new Vector3(-3f, .2f, 3f));
            var island = puzzle.transform.TransformPoint(new Vector3(0, PuzzleAssetsHeight + .05f, 4.3f));
            Assert.True(map.InPit(chasm), "The chasm floor is a pit.");
            Assert.False(map.Deadly(chasm), "The puzzle chasm is not lethal by default.");
            Assert.False(map.InPit(island), "The island top is safe ground.");

            Move(crates[0], OnPlate(plates[0]));
            Tick(25, puzzle);
            Assert.False(pedestal.Active, "One plate is not enough.");
            Move(crates[1], OnPlate(plates[1]));
            Tick(25, puzzle);
            Assert.True(pedestal.Active, "Both island plates open the pedestal.");
        }

        [Test]
        public void ACrateOffTheHiddenRouteVanishesToItsStartAndOnTheRouteItReachesThePlate()
        {
            var puzzle = Puzzle("Assets/Environment/Puzzles/Floor3Route.prefab");
            var route = puzzle.GetComponent<CrateRoute>();
            var pedestal = puzzle.GetComponentInChildren<PuzzlePedestal>();
            var plate = puzzle.GetComponentInChildren<PressurePlate>();
            var crate = Crates(puzzle).Single();
            var start = crate.transform.position;
            Assert.False(route.InField(start), "The crate waits outside the tiles.");

            foreach (Transform cell in route.Route)
            {
                Move(crate, cell.position + Vector3.up * .31f);
                Assert.AreEqual(0, route.Sweep(), $"{cell.name} is on the route.");
            }
            // A tile beside the first cell is off the route.
            var first = route.Route.GetChild(0);
            Move(crate, first.position + first.right * first.lossyScale.x + Vector3.up * .31f);
            Assert.True(route.Strays(crate.Body.position));
            Assert.AreEqual(1, route.Sweep(), "The crate off the route vanishes.");
            Assert.That(Vector3.Distance(crate.Body.position, start), Is.LessThan(.01f), "It comes back to its start.");

            Move(crate, OnPlate(plate));
            Assert.AreEqual(0, route.Sweep(), "The plate lies on the last cell of the route.");
            Tick(25, puzzle);
            Assert.True(pedestal.Active, "The crate on the goal plate opens the pedestal.");

            var sheet = puzzle.GetComponentInChildren<RouteSketch>();
            Assert.NotNull(sheet.Sheet, "The hint sheet is drawn.");
            var pixels = sheet.Sheet.GetPixels32();
            Assert.That(pixels.Count(p => p.r < 100), Is.GreaterThan(200), "The sheet shows the dotted route in ink.");
        }

        [Test]
        public void TheVanesOpenThePedestalOnlyWhenAllThreePointTheRiddlesWays()
        {
            var puzzle = Puzzle("Assets/Environment/Puzzles/Floor4Vanes.prefab");
            var pedestal = puzzle.GetComponentInChildren<PuzzlePedestal>();
            var vanes = puzzle.GetComponentsInChildren<WeatherVane>().OrderBy(v => v.transform.localPosition.x).ToArray();
            Assert.AreEqual(3, vanes.Length);
            CollectionAssert.AreEqual(new[] { Compass.North, Compass.East, Compass.West }, vanes.Select(v => v.Answer).ToArray());
            Assert.True(vanes.All(v => v.Heading == Compass.South), "Every vane starts towards the south.");

            // A cat in front of a vane aims at it.
            var actor = new CrewMember { id = "reader", position = vanes[0].transform.position + Vector3.back * 1.4f, yaw = 0, pitch = 0 };
            var target = CrewMotion.Aim(actor);
            Assert.NotNull(target, "The vane is in reach.");
            Assert.AreEqual(StationKind.Vane, target.kind);

            for (int i = 0; i < 2; i++) vanes[0].Turn();
            for (int i = 0; i < 3; i++) vanes[1].Turn();
            Tick(3, puzzle);
            Assert.AreEqual(Compass.North, vanes[0].Heading);
            Assert.AreEqual(Compass.East, vanes[1].Heading);
            Assert.AreEqual((int)Compass.East, state.values[vanes[1].Id - 1], "The snapshot carries the heading.");
            Assert.False(pedestal.Active, "The third vane still points south.");
            vanes[2].Turn();
            Tick(3, puzzle);
            Assert.True(pedestal.Active, "North, east and west open the pedestal.");
        }
    }
}
#endif
