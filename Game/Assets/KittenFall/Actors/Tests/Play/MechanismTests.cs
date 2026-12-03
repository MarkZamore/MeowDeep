using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep.Tests
{
    // Pressure plates, levers and the door they open, built like their prefabs on a test floor far from the map.
    public sealed class MechanismTests
    {
        const float Step = .02f;
        static readonly Vector3 Field = new Vector3(-760, 120, -700);
        readonly List<Object> created = new List<Object>();
        readonly List<PuzzleDoor> doors = new List<PuzzleDoor>();
        WorldState state;
        CrewMember[] savedCrew;
        WorldMap previousMap;
        SimulationMode savedMode;

        [SetUp]
        public void Prepare()
        {
            savedCrew = Expedition.I.State.crew;
            previousMap = WorldMap.Current;
            savedMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            Make(new GameObject("Puzzle fixture")).AddComponent<WorldMap>();
            var floor = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = Field + Vector3.down * .1f;
            floor.transform.localScale = new Vector3(12, .2f, 12);
            state = new WorldState();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Restore()
        {
            Physics.simulationMode = savedMode;
            Expedition.I.State.crew = savedCrew;
            foreach (var item in created) if (item) Object.DestroyImmediate(item);
            created.Clear();
            doors.Clear();
            if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
        }

        GameObject Make(GameObject item)
        {
            created.Add(item);
            return item;
        }

        static Scene Here => SceneManager.GetActiveScene();

        void Tick(int ticks, ReachArms arms = null, CrewMember actor = null, PilotInput input = default)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (arms) arms.Simulate(actor, input, Step);
                Mechanism.Simulate(state, Here, Step);
                foreach (var door in doors) door.Step(Step);
                Physics.Simulate(Step);
            }
        }

        PressurePlate Plate(Vector3 at, string group, float minWeight = 5f)
        {
            var root = Make(new GameObject("Plate " + group));
            root.transform.position = at;
            var pad = root.AddComponent<BoxCollider>();
            pad.size = new Vector3(.9f, .06f, .9f);
            pad.center = new Vector3(0, .03f, 0);
            var top = new GameObject("Top").transform;
            top.SetParent(root.transform, false);
            var plate = root.AddComponent<PressurePlate>();
            plate.Bind(top);
            plate.Group = group;
            plate.MinWeight = minWeight;
            return plate;
        }

        PuzzleDoor Door(Vector3 at, string group, int plates, int levers)
        {
            var root = Make(new GameObject("Door " + group));
            root.transform.position = at;
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            leaf.transform.SetParent(root.transform, false);
            leaf.transform.localPosition = new Vector3(0, 1.3f, 0);
            leaf.transform.localScale = new Vector3(1.6f, 2.6f, .12f);
            leaf.AddComponent<Rigidbody>().isKinematic = true;
            var door = root.AddComponent<PuzzleDoor>();
            door.Bind(leaf.transform);
            door.Group = group;
            door.PlatesNeeded = plates;
            door.LeversNeeded = levers;
            doors.Add(door);
            return door;
        }

        // The lab lever: the handle leans 30 degrees back and swings 60 degrees forward on its hinge.
        PuzzleLever Lever(Vector3 at, float yaw, string group)
        {
            var root = Make(new GameObject("Lever " + group));
            root.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var foot = root.AddComponent<BoxCollider>();
            foot.size = new Vector3(.34f, .14f, .26f);
            foot.center = new Vector3(0, .07f, 0);
            var handle = new GameObject("Handle");
            handle.transform.SetParent(root.transform, false);
            handle.transform.localPosition = new Vector3(0, .12f, 0);
            handle.transform.localRotation = Quaternion.Euler(-30f, 0, 0);
            var shaft = handle.AddComponent<CapsuleCollider>();
            shaft.direction = 1;
            shaft.radius = .04f;
            shaft.height = .78f;
            shaft.center = new Vector3(0, .39f, 0);
            var grip = handle.AddComponent<CapsuleCollider>();
            grip.direction = 0;
            grip.radius = .055f;
            grip.height = .4f;
            grip.center = new Vector3(0, .8f, 0);
            var body = handle.AddComponent<Rigidbody>();
            body.angularDamping = 2f;
            body.linearDamping = .2f;
            handle.AddComponent<PhysicsProp>().Weight = 3f;
            var hinge = handle.AddComponent<HingeJoint>();
            hinge.axis = Vector3.right;
            hinge.anchor = Vector3.zero;
            hinge.useLimits = true;
            hinge.limits = new JointLimits { min = 0f, max = 60f };
            var lever = root.AddComponent<PuzzleLever>();
            lever.Bind(handle.transform);
            lever.Group = group;
            Physics.SyncTransforms();
            return lever;
        }

        PhysicsProp Crate(Vector3 center, float weight)
        {
            var crate = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            crate.transform.position = center;
            crate.transform.localScale = Vector3.one * .6f;
            crate.AddComponent<Rigidbody>();
            var prop = crate.AddComponent<PhysicsProp>();
            prop.Weight = weight;
            Physics.SyncTransforms();
            return prop;
        }

        static Vector3 OnPlate(PressurePlate plate) => plate.transform.position + Vector3.up * .37f;

        static void Move(PhysicsProp crate, Vector3 to)
        {
            crate.Body.position = to;
            crate.Body.linearVelocity = crate.Body.angularVelocity = Vector3.zero;
            crate.transform.position = to;
            Physics.SyncTransforms();
        }

        [Test]
        public void ACrateOnAPlatePressesItAndTakingItOffReleasesIt()
        {
            var plate = Plate(Field + new Vector3(0, 0, 1.5f), "P");
            var light = Crate(Field + new Vector3(-2, .31f, 0), 2f);
            var crate = Crate(Field + new Vector3(2, .31f, 0), 6f);
            Mechanism.Collect(Here);

            Move(light, OnPlate(plate));
            Tick(25);
            Assert.False(plate.Active, "Two kilograms do not press a five kilogram plate.");

            Move(light, Field + new Vector3(-2, .31f, 0));
            Move(crate, OnPlate(plate));
            Tick(25);
            Assert.True(plate.Active, "A six kilogram crate presses the plate.");
            Assert.True(state.switches[plate.Id - 1], "The snapshot carries the pressed plate.");

            Move(crate, Field + new Vector3(2, .31f, 0));
            Tick(5);
            Assert.True(plate.Active, "The plate waits a moment before it springs back.");
            Tick(15);
            Assert.False(plate.Active, "Taking the crate off releases the plate.");
            Assert.False(state.switches[plate.Id - 1]);
        }

        [Test]
        public void DoorSinksIntoTheFloorOnceEnoughPlatesOfItsGroupArePressedAndRisesAgain()
        {
            var plates = new[]
            {
                Plate(Field + new Vector3(-1.2f, 0, 0), "Room"), Plate(Field + new Vector3(0, 0, 0), "Room"),
                Plate(Field + new Vector3(1.2f, 0, 0), "Room")
            };
            var other = Plate(Field + new Vector3(0, 0, -1.5f), "Other");
            var door = Door(Field + new Vector3(0, 0, 2.5f), "Room", 2, 0);
            var leaf = door.Leaf.GetComponent<Collider>();
            var first = Crate(Field + new Vector3(-3, .31f, -3), 6f);
            var second = Crate(Field + new Vector3(3, .31f, -3), 6f);
            Mechanism.Collect(Here);

            Move(first, OnPlate(plates[0]));
            Move(second, OnPlate(other));
            Tick(25);
            Assert.False(door.Active, "A plate of another group does not count.");
            Assert.That(leaf.bounds.max.y - Field.y, Is.EqualTo(2.6f).Within(.01f), "The closed leaf fills the frame.");

            Move(second, OnPlate(plates[2]));
            Tick(2);
            Assert.True(door.Active, "Two of the three plates of the group open the door.");
            Tick(28);
            float half = leaf.bounds.max.y - Field.y;
            Assert.That(half, Is.InRange(.3f, 2.4f), "The leaf is on its way down after half a second.");
            Assert.That(door.Leaf.position.x - door.transform.position.x, Is.EqualTo(0f).Within(.001f), "The leaf only sinks.");
            Tick(40);
            Assert.That(door.Progress, Is.EqualTo(1f));
            Assert.That(leaf.bounds.max.y - Field.y, Is.LessThanOrEqualTo(0f), "The open leaf is sunk into the floor.");

            Move(second, Field + new Vector3(3, .31f, -3));
            Tick(20);
            Assert.False(door.Active, "Taking a crate off closes the door again.");
            Tick(80);
            Assert.That(door.Progress, Is.EqualTo(0f));
            Assert.That(leaf.bounds.max.y - Field.y, Is.EqualTo(2.6f).Within(.01f), "The closed leaf is back in the frame.");
        }

        [Test]
        public void ADoorThatStaysOpenKeepsOpenAndAClosingLeafWaitsForACrateInTheDoorway()
        {
            var plate = Plate(Field + new Vector3(0, 0, -1), "Room");
            var door = Door(Field + new Vector3(0, 0, 2), "Room", -1, 0);
            var crate = Crate(Field + new Vector3(3, .31f, -3), 6f);
            var stuck = Crate(Field + new Vector3(-3, .31f, -3), 6f);
            Mechanism.Collect(Here);

            Move(crate, OnPlate(plate));
            Tick(80);
            Assert.That(door.Progress, Is.EqualTo(1f), "Every plate of the group opens the door.");
            // Something now lies in the doorway, so the leaf must not rise through it.
            Move(stuck, door.transform.position + Vector3.up * .31f);
            Move(crate, Field + new Vector3(3, .31f, -3));
            Tick(40);
            Assert.False(door.Active);
            Assert.That(door.Progress, Is.EqualTo(1f), "The leaf waits below a crate in the doorway.");
            Move(stuck, Field + new Vector3(-3, .31f, -3));
            Tick(90);
            Assert.That(door.Progress, Is.EqualTo(0f), "A clear doorway closes.");

            door.StayOpen = true;
            Move(crate, OnPlate(plate));
            Tick(10);
            Move(crate, Field + new Vector3(3, .31f, -3));
            Tick(40);
            Assert.True(door.Active, "A door that stays open does not close when the crate is taken off.");
        }

        [Test]
        public void APawPullsTheLeverOverAndItsDoorOpens()
        {
            // The cat looks along +Z at the lever, whose forward side faces the cat.
            var actor = new CrewMember { id = "puller", index = 0, position = Field, grounded = true, pitch = 15.5f };
            Expedition.I.State.crew = new[] { actor };
            var body = ActorStage.Body(actor);
            Assert.NotNull(body, "The test map did not create a body.");
            var arms = body.Arms;
            var lever = Lever(Field + new Vector3(0, 0, .65f), 180f, "Hall");
            var door = Door(Field + new Vector3(2.5f, 0, 2f), "Hall", 0, 1);
            Mechanism.Collect(Here);
            Tick(10);
            Assert.That(lever.Tilt, Is.InRange(-32f, -28f), "The handle rests on its hinge leaning away from the cat.");
            Assert.False(lever.Active);
            Assert.False(door.Active);

            var reach = new PilotInput { reachRight = true, pitch = 15.5f };
            Tick(15, arms, actor, reach);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "The right paw did not grip the lever handle.");
            // Looking down pulls the handle over the top towards the cat.
            for (int i = 0; i < 30; i++)
            {
                actor.pitch = Mathf.Lerp(15.5f, 70f, i / 29f);
                reach.pitch = actor.pitch;
                Tick(1, arms, actor, reach);
            }
            Tick(30, arms, actor, reach);
            Tick(40, arms, actor, default);
            // The handle may come to rest against the cat before its forward stop, but well past the middle.
            Assert.That(lever.Tilt, Is.GreaterThan(12f), "The pulled handle falls forward and stays there.");
            Assert.True(lever.Active, "The pulled lever is on.");
            Assert.True(door.Active, "The lever of the group opens its door.");
        }
    }
}
