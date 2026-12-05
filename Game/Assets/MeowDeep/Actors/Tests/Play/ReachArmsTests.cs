using System.Collections.Generic;
using Meowdeep.LevelAssets;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class ReachArmsTests
    {
        const float Step = .02f;
        static readonly Vector3 Field = new Vector3(-700, 120, -700);
        readonly List<Object> created = new List<Object>();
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
            Make(new GameObject("Reach fixture")).AddComponent<WorldMap>();
            var floor = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = Field + Vector3.down * .1f;
            floor.transform.localScale = new Vector3(12, .2f, 12);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Restore()
        {
            Physics.simulationMode = savedMode;
            Expedition.I.State.crew = savedCrew;
            foreach (var item in created) if (item) Object.DestroyImmediate(item);
            created.Clear();
            if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
        }

        GameObject Make(GameObject item)
        {
            created.Add(item);
            return item;
        }

        static CrewMember Cat(string id, int index, Vector3 feet, float pitch = 0) =>
            new CrewMember { id = id, index = index, position = feet, grounded = true, pitch = pitch };

        static ReachArms Arms(CrewMember member)
        {
            var body = ActorStage.Body(member);
            Assert.NotNull(body, "The test map did not create a body.");
            Assert.NotNull(body.Arms, "The body has no paws.");
            return body.Arms;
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

        // A plank lying on the floor and pointing away from the cat, its near end at the given point.
        PhysicsProp Plank(Vector3 nearEnd, float length, float weight)
        {
            var plank = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            plank.transform.localScale = new Vector3(.62f, .15f, length);
            plank.transform.position = nearEnd + new Vector3(0, .075f, length * .5f);
            plank.AddComponent<Rigidbody>();
            var prop = plank.AddComponent<PhysicsProp>();
            prop.Weight = weight;
            prop.Beam = true;
            Physics.SyncTransforms();
            return prop;
        }

        static void Run(ReachArms arms, CrewMember actor, PilotInput input, int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                arms.Simulate(actor, input, Step);
                Physics.Simulate(Step);
            }
        }

        [Test]
        public void ABriefTugPastFullReachDoesNotDropTheProp()
        {
            var actor = Cat("tug", 0, Field, 38f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            var crate = Crate(Field + new Vector3(0f, .3f, .85f), 6f);
            PhysicsProp.Collect(crate.gameObject.scene);
            var reach = new PilotInput { reachRight = true };
            Run(arms, actor, reach, 12);
            Assert.AreEqual(ArmGrip.Prop, arms.Holding(false));

            var heldAt = crate.Body.position;
            var settings = arms.Settings;
            var shoulder = ArmRules.Shoulder(ArmFrame.Of(actor), false, settings);
            var tugged = shoulder + Vector3.forward * (settings.length * (settings.stretchLimit + .2f));
            crate.Body.position += tugged - GripOn(actor.rightArm, crate);
            Assert.True(ArmRules.Overstretched(shoulder, GripOn(actor.rightArm, crate), settings));
            Run(arms, actor, reach, 1);
            Assert.AreEqual(ArmGrip.Prop, arms.Holding(false), "A short physics impulse should not release the paw.");

            crate.Body.position = heldAt;
            crate.Body.linearVelocity = Vector3.zero;
            Run(arms, actor, reach, 2);
            Assert.AreEqual(ArmGrip.Prop, arms.Holding(false));
        }

        [Test]
        public void OnePawLiftsALightCrateButOnlyDragsAHeavyOne()
        {
            float Lift(float weight)
            {
                var actor = Cat("lifter" + weight, 0, Field, 42f);
                Expedition.I.State.crew = new[] { actor };
                var arms = Arms(actor);
                var crate = Crate(Field + new Vector3(0, .3f, .85f), weight);
                var shape = crate.GetComponent<Collider>();
                var reach = new PilotInput { reachRight = true, pitch = 42f };
                Run(arms, actor, reach, 15);
                Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), $"The right paw did not grip the {weight} kg crate.");
                Assert.That(actor.rightArm.grip, Is.EqualTo(ArmGrip.Prop));
                Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.None), "The left paw stayed folded.");
                actor.pitch = -5f;
                Run(arms, actor, reach, 75);
                // A paw may tilt a heavy crate by its edge, but the crate must not leave the floor.
                float lift = shape.bounds.min.y - Field.y;
                Run(arms, actor, default, 2);
                Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.None), "Releasing the button lets go.");
                Object.DestroyImmediate(crate.gameObject);
                ActorStage.Body(actor).Controller.enabled = false;
                return lift;
            }

            // The paw holds the crate off its centre, so the hanging crate tilts and its lowest corner rises less.
            Assert.That(Lift(6f), Is.GreaterThan(.12f), "A light crate is lifted clear of the floor.");
            Assert.That(Lift(40f), Is.LessThan(.03f), "A heavy crate keeps touching the floor.");
        }

        [Test]
        public void AnItemInThePawsKeepsBothPawsFoldedUntilItGoesBackToItsSlot()
        {
            var actor = Cat("holder", 0, Field, 42f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            var crate = Crate(Field + new Vector3(0, .3f, .85f), 6f);
            actor.quickSlots[0] = LootKinds.Slot(LootKinds.TestCube, "");
            actor.selectedSlot = 1;
            var both = new PilotInput { reachLeft = true, reachRight = true, pitch = 42f };
            Run(arms, actor, both, 15);
            Assert.That(actor.leftArm.extend + actor.rightArm.extend, Is.Zero, "The paws stay folded while holding the cube.");
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.None));
            arms.Present(actor, false, ArmFrame.Of(actor, 0, 42f), Step);
            Assert.False(arms.Visible(true) || arms.Visible(false), "Folded paws are not drawn.");

            // The cube goes back to its quick slot: the paws work again, and taking an item lets their load go.
            actor.selectedSlot = Hotbar.Hands;
            Run(arms, actor, both, 15);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "Empty paws grip the crate.");
            actor.selectedSlot = 1;
            Run(arms, actor, both, 1);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.None));
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.None), "Taking an item drops what the paws held.");
            Object.DestroyImmediate(crate.gameObject);
        }

        [Test]
        public void CarryingSpendsStaminaAndATiredPawDropsItsLoad()
        {
            var actor = Cat("porter", 0, Field + Vector3.up * .03f, 42f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            var crate = Crate(Field + new Vector3(0, .3f, .85f), 6f);
            var reach = new PilotInput { reachRight = true, pitch = 42f };
            Run(arms, actor, reach, 15);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop));
            Assert.That(CrewMotion.CarryCost(actor), Is.EqualTo(ActorTuning.CarryCost(1, 6f)).Within(.001f));
            float start = actor.stamina;
            for (int i = 0; i < 50; i++)
            {
                var feet = actor.position;
                CrewMotion.Step(actor, reach, Step);
                arms.Simulate(actor, reach, Step, feet);
                Physics.Simulate(Step);
            }
            Assert.That(actor.stamina, Is.EqualTo(start - ActorTuning.CarryCost(1, 6f)).Within(.03f), "A second of carrying costs stamina.");

            actor.stamina = 0f;
            Run(arms, actor, reach, 1);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.None), "An exhausted paw lets the crate go.");
            actor.stamina = ActorTuning.CarryMinStamina * .5f;
            Run(arms, actor, reach, 20);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.None), "A tired paw only rests on the crate.");
            actor.stamina = ActorTuning.CarryMinStamina;
            for (int i = 0; i < 30 && arms.Holding(false) != ArmGrip.Prop; i++) Run(arms, actor, reach, 1);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "With some stamina back the paw grips again.");
            Run(arms, actor, default, 2);
            Object.DestroyImmediate(crate.gameObject);
        }

        [Test]
        public void PawAnchorsOnWallsAndPartnersWithoutMovingThemAndLetsGoWhenStretched()
        {
            var actor = Cat("climber", 0, Field);
            var mate = Cat("mate", 1, Field + new Vector3(4, 0, .8f));
            Expedition.I.State.crew = new[] { actor, mate };
            var arms = Arms(actor);
            var wall = Make(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.transform.position = Field + new Vector3(0, 1, .95f);
            wall.transform.localScale = new Vector3(2, 2, .1f);
            Physics.SyncTransforms();

            var reach = new PilotInput { reachLeft = true };
            Run(arms, actor, reach, 15);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Surface));
            Assert.That(actor.leftArm.target, Is.Zero);
            Assert.That(actor.leftArm.hand.z - Field.z, Is.EqualTo(.9f).Within(.03f), "The paw grips the wall face.");
            arms.Present(actor, false, ArmFrame.Of(actor), Step);
            Assert.That(arms.DrawnHand(true).z - Field.z, Is.LessThan(.9f - arms.Settings.handRadius * .8f),
                "The drawn paw stays outside the wall.");
            Vector3 feet = actor.position;
            Run(arms, actor, reach, 30);
            Assert.That(actor.position, Is.EqualTo(feet), "Holding a wall does not pull the cat.");
            actor.position = Field + Vector3.back * 1.2f * ActorTuning.CatScale;
            Run(arms, actor, reach, 1);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.None), "Overstretching breaks the grip.");
            Run(arms, actor, default, 10);

            wall.SetActive(false);
            actor.position = Field + new Vector3(4, 0, 0);
            var partner = ActorStage.Body(mate).transform;
            Physics.SyncTransforms();
            Vector3 before = partner.position;
            Run(arms, actor, reach, 15);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Crew));
            Assert.That(actor.leftArm.target, Is.EqualTo(mate.index + 1));
            Run(arms, actor, reach, 30);
            Assert.That(partner.position, Is.EqualTo(before), "A partner is held, not lifted.");
            Assert.That(mate.position, Is.EqualTo(Field + new Vector3(4, 0, .8f)));
        }

        [Test]
        public void GripTethersTheCatToAHeavyCrateButLetsItCarryALightOne()
        {
            float Walk(float weight, out float dragged)
            {
                var actor = Cat("tether" + weight, 0, Field + Vector3.up * .03f, 42f);
                Expedition.I.State.crew = new[] { actor };
                var arms = Arms(actor);
                var crate = Crate(Field + new Vector3(0, .3f, .85f), weight);
                var shape = crate.GetComponent<Collider>();
                var reach = new PilotInput { reachRight = true, pitch = 42f };
                Run(arms, actor, reach, 15);
                Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), $"The paw did not grip the {weight} kg crate.");
                // A crate without a session id keeps its grip point in world space.
                Vector3 Anchor() => actor.rightArm.target != 0
                    ? crate.Body.position + crate.Body.rotation * actor.rightArm.hand : actor.rightArm.hand;
                var back = new PilotInput { reachRight = true, pitch = 42f, move = Vector2.down };
                float start = actor.position.z;
                var origin = crate.Body.position;
                for (int i = 0; i < 100; i++)
                {
                    var feet = actor.position;
                    CrewMotion.Step(actor, back, Step);
                    arms.Simulate(actor, back, Step, feet);
                    Physics.Simulate(Step);
                    var anchor = Anchor();
                    var shoulder = ArmRules.Shoulder(ArmFrame.Of(actor), false, arms.Settings);
                    Assert.That(Vector3.Distance(shoulder, anchor), Is.LessThan(arms.Settings.length + .05f),
                        "The cat stays within one arm length of its grip.");
                }
                Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "Walking away does not tear the paw off.");
                float moved = start - actor.position.z;
                dragged = ActorTuning.Horizontal(crate.Body.position - origin).magnitude;
                Run(arms, actor, default, 2);
                Object.DestroyImmediate(crate.gameObject);
                ActorStage.Body(actor).Controller.enabled = false;
                return moved;
            }

            float heavy = Walk(40f, out float heavyDrag);
            Assert.That(heavyDrag, Is.LessThan(.15f), "One paw cannot drag the heavy crate.");
            Assert.That(heavy, Is.LessThan(1f * ActorTuning.CatScale), "The heavy crate holds the cat at arm length.");
            float light = Walk(6f, out float lightDrag);
            Assert.That(light, Is.GreaterThan(1.5f), "A light crate is carried along.");
            Assert.That(lightDrag, Is.GreaterThan(1.2f));
        }

        [Test]
        public void TwoPawsHoldALiftedCrateSteady()
        {
            var actor = Cat("steady", 0, Field, 42f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            var crate = Crate(Field + new Vector3(0, .3f, .85f), 16f);
            // The left paw grips first and starts to pull; the right paw joins while the crate moves.
            Run(arms, actor, new PilotInput { reachLeft = true, pitch = 42f }, 15);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Prop));
            actor.pitch = 20f;
            Run(arms, actor, new PilotInput { reachLeft = true, pitch = 20f }, 10);
            var both = new PilotInput { reachLeft = true, reachRight = true, pitch = 20f };
            for (int i = 0; i < 30 && arms.Holding(false) != ArmGrip.Prop; i++) Run(arms, actor, both, 1);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "The right paw did not join on the crate.");
            actor.pitch = -5f;
            both.pitch = -5f;
            Run(arms, actor, both, 100);
            Assert.That(crate.GetComponent<Collider>().bounds.min.y - Field.y, Is.GreaterThan(.2f), "Two paws lift the 16 kg crate.");
            Jitter(arms, actor, both, crate.Body, out float shake, out float wobble, out float drift, out float turn);
            Assert.That(shake, Is.LessThan(.002f), "The held crate does not shake.");
            Assert.That(wobble, Is.LessThan(.25f), "The held crate does not wobble.");
            Assert.That(drift, Is.LessThan(.05f), "The held crate settles instead of sagging away.");
            Assert.That(turn, Is.LessThan(5f), "The held crate keeps its hold pose.");
        }

        [Test]
        public void OnePawOnlyDragsAPlankButBothPawsCarryItLevel()
        {
            var actor = Cat("plank", 0, Field, 42f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            var plank = Plank(Field + new Vector3(0, 0, .9f), 4f, 24f);
            var shape = plank.GetComponent<Collider>();
            var one = new PilotInput { reachLeft = true, pitch = 42f };
            Run(arms, actor, one, 15);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Prop), "The left paw did not take the plank.");
            actor.pitch = one.pitch = 30f;
            Run(arms, actor, one, 100);
            Assert.That(shape.bounds.min.y - Field.y, Is.LessThan(.05f), "One paw cannot lift the 24 kg plank off the floor.");
            var both = new PilotInput { reachLeft = true, reachRight = true, pitch = 30f };
            for (int i = 0; i < 40 && arms.Holding(false) != ArmGrip.Prop; i++) Run(arms, actor, both, 1);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "The right paw did not join on the plank.");
            Run(arms, actor, both, 150);
            Assert.That(shape.bounds.min.y - Field.y, Is.GreaterThan(.2f), "Both paws lift the plank.");
            var along = plank.transform.forward;
            Assert.That(Vector3.Angle(along, Vector3.ProjectOnPlane(along, Vector3.up)), Is.LessThan(8f),
                "The plank rides level although the paws hold it by one end.");
            Jitter(arms, actor, both, plank.Body, out float shake, out float wobble, out float drift, out _);
            Assert.That(shake, Is.LessThan(.003f), "The carried plank does not shake.");
            Assert.That(wobble, Is.LessThan(.3f), "The carried plank does not wobble.");
            Assert.That(drift, Is.LessThan(.06f), "The carried plank does not sag away.");
        }

        // Over one second of steady holding: the sharpest tick-to-tick jerk of a held load in position (metres)
        // and angle (degrees), which is what reads as shaking, and how far it drifts and turns in all, which
        // also counts the slow settling of a load under its own weight.
        static void Jitter(ReachArms arms, CrewMember actor, PilotInput input, Rigidbody body,
            out float shake, out float wobble, out float drift, out float turn)
        {
            var start = body.position;
            var startTurn = body.rotation;
            Vector3 before = start, step = Vector3.zero;
            Quaternion was = startTurn, spin = Quaternion.identity;
            shake = wobble = drift = turn = 0f;
            for (int i = 0; i < 50; i++)
            {
                Run(arms, actor, input, 1);
                var nextStep = body.position - before;
                var nextSpin = body.rotation * Quaternion.Inverse(was);
                if (i > 0)
                {
                    shake = Mathf.Max(shake, (nextStep - step).magnitude);
                    wobble = Mathf.Max(wobble, Quaternion.Angle(nextSpin, spin));
                }
                step = nextStep;
                spin = nextSpin;
                before = body.position;
                was = body.rotation;
                drift = Mathf.Max(drift, Vector3.Distance(start, body.position));
                turn = Mathf.Max(turn, Quaternion.Angle(startTurn, body.rotation));
            }
        }

        // World grip point of a paw on a crate without a session id or with one.
        static Vector3 GripOn(ArmState arm, PhysicsProp crate) =>
            arm.target != 0 ? crate.Body.position + crate.Body.rotation * arm.hand : arm.hand;

        [Test]
        public void PawsOnDifferentFacesHoldTheCrateSteadyAndOutOfTheArms()
        {
            var actor = Cat("faces", 0, Field, 55f);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            // One paw cannot lift 30 kg, so the crate waits on the floor for the second paw.
            var crate = Crate(Field + new Vector3(0, .3f, .85f), 30f);
            var body = crate.Body;
            Run(arms, actor, new PilotInput { reachLeft = true, pitch = 55f }, 15);
            Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Prop), "The left paw did not grip the front face.");
            var front = Quaternion.Inverse(body.rotation) * (GripOn(actor.leftArm, crate) - body.position);
            actor.pitch = 28f;
            var both = new PilotInput { reachLeft = true, reachRight = true, pitch = 28f };
            for (int i = 0; i < 30 && arms.Holding(false) != ArmGrip.Prop; i++) Run(arms, actor, both, 1);
            Assert.That(arms.Holding(false), Is.EqualTo(ArmGrip.Prop), "The right paw did not grip the top face.");
            var top = Quaternion.Inverse(body.rotation) * (GripOn(actor.rightArm, crate) - body.position);
            Assert.That(front.z, Is.LessThan(-.25f), "The left paw holds the front face.");
            Assert.That(top.y, Is.GreaterThan(.25f), "The right paw holds the top face.");

            actor.pitch = both.pitch = 0f;
            Run(arms, actor, both, 120);
            Assert.That(crate.GetComponent<Collider>().bounds.min.y - Field.y, Is.GreaterThan(.05f), "Two paws lift the crate off the floor.");
            Jitter(arms, actor, both, body, out float shake, out float wobble, out float drift, out float turn);
            var shape = crate.GetComponent<Collider>();
            for (int i = 0; i < 30; i++)
            {
                Run(arms, actor, both, 1);
                for (int side = 0; side < 2; side++)
                {
                    // The arm from the shoulder to just short of its paw stays outside the held crate.
                    var shoulder = ArmRules.Shoulder(ArmFrame.Of(actor), side == 0, arms.Settings);
                    var grip = GripOn(side == 0 ? actor.leftArm : actor.rightArm, crate);
                    var elbow = Vector3.Lerp(shoulder, grip, .75f);
                    Assert.That(Vector3.Distance(shape.ClosestPoint(elbow), elbow), Is.GreaterThan(.01f),
                        $"The {(side == 0 ? "left" : "right")} arm passes through the crate.");
                }
            }
            Assert.That(shake, Is.LessThan(.002f), "The crate held by two faces does not shake.");
            Assert.That(wobble, Is.LessThan(.25f), "The crate held by two faces does not wobble.");
            Assert.That(drift, Is.LessThan(.05f), "The crate held by two faces settles instead of sagging away.");
            Assert.That(turn, Is.LessThan(5f), "The crate held by two faces keeps its hold pose.");
        }

        [Test]
        public void PawsAreHiddenUntilTheirButtonStretchesThem()
        {
            var actor = Cat("viewer", 0, Field);
            Expedition.I.State.crew = new[] { actor };
            var arms = Arms(actor);
            arms.Present(actor, false, ArmFrame.Of(actor), Step);
            Assert.False(arms.Visible(true));
            Assert.False(arms.Visible(false));
            Run(arms, actor, new PilotInput { reachLeft = true }, 6);
            arms.Present(actor, false, ArmFrame.Of(actor), Step);
            Assert.True(arms.Visible(true), "The left button shows the left paw.");
            Assert.False(arms.Visible(false), "The right paw stays hidden.");
            Run(arms, actor, default, 12);
            for (int i = 0; i < 30; i++) arms.Present(actor, false, ArmFrame.Of(actor), Step);
            Assert.False(arms.Visible(true), "The folded paw hides again.");
        }

        // A door like the floors' doors: the leaf turns a quarter round its hinge, and the collider turns with it.
        // A positive angle swings the leaf to -z.
        FloorDoor Door(Vector3 hinge, int index)
        {
            var root = Make(new GameObject("Paw door"));
            root.SetActive(false);
            root.transform.position = hinge;
            var motion = root.AddComponent<LocationMotion>();
            motion.closedLocalPosition = motion.openLocalPosition = hinge;
            motion.openLocalRotation = Quaternion.Euler(0, 90, 0);
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.transform.SetParent(root.transform, false);
            leaf.transform.localPosition = new Vector3(.6f, 1.1f, 0);
            leaf.transform.localScale = new Vector3(1.2f, 2.2f, .1f);
            var door = root.AddComponent<FloorDoor>();
            door.motion = motion;
            door.leaf = leaf.GetComponent<Collider>();
            door.index = index;
            root.SetActive(true);
            Physics.SyncTransforms();
            return door;
        }

        // The paws, then the door, then physics: the order of the host's step.
        static void Run(ReachArms arms, CrewMember actor, FloorDoor door, ref PilotInput input, float stroke, int ticks)
        {
            var state = Expedition.I.State;
            for (int i = 0; i < ticks; i++)
            {
                input.doorDrag = DoorRules.AddDrag(input.doorDrag, stroke);
                arms.Simulate(actor, input, Step);
                door.Step(state, Step);
                Physics.Simulate(Step);
            }
        }

        static float LeafZ(FloorDoor door) => door.leaf.bounds.center.z;

        [Test]
        public void AMouseStrokePushesADoorAwayAndPullsItTowardsTheCat()
        {
            var state = Expedition.I.State;
            int openDoors = state.openDoors, reversedDoors = state.reversedDoors;
            var angles = state.doorAngles;
            const int index = 30;
            const int bit = 1 << index;
            try
            {
                state.openDoors &= ~bit;
                state.reversedDoors &= ~bit;
                state.doorAngles = System.Array.Empty<float>();
                // The leaf closes the doorway in front of the cat, from x -0.6 to 0.6 one metre ahead.
                var hinge = Field + new Vector3(-.6f, 0, 1f);
                var door = Door(hinge, index);
                float shutZ = LeafZ(door);
                var pusher = Cat("pusher", 0, Field);
                state.crew = new[] { pusher };
                var arms = Arms(pusher);
                var input = new PilotInput { reachLeft = true };
                Run(arms, pusher, door, ref input, 0f, 12);
                Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Surface), "The paw holds the leaf.");
                Assert.Zero(door.Angle, "Holding the leaf alone does not turn it.");
                Run(arms, pusher, door, ref input, 1f, 8);
                Assert.That(door.Angle, Is.LessThan(-.09f), "A short stroke forward already turns the leaf.");
                Assert.That(LeafZ(door), Is.GreaterThan(shutZ + .02f), "The leaf swings away from the cat.");
                Assert.AreNotEqual(0, state.openDoors & bit);
                Assert.That(state.doorAngles[index], Is.EqualTo(door.Angle).Within(.001f), "The snapshot carries the angle.");
                float released = door.Angle;
                input = default;
                Run(arms, pusher, door, ref input, 0f, 10);
                Assert.That(door.Angle, Is.LessThan(released - .02f), "The leaf keeps swinging after the paw lets go.");
                Object.DestroyImmediate(door.gameObject);
                ActorStage.Body(pusher).Controller.enabled = false;

                state.openDoors &= ~bit;
                state.reversedDoors &= ~bit;
                state.doorAngles = System.Array.Empty<float>();
                door = Door(hinge, index);
                // Close to the doorway the cat stands where the leaf swings, so a pull stops at the cat.
                var puller = Cat("puller", 0, Field + new Vector3(0, 0, .2f));
                state.crew = new[] { puller };
                arms = Arms(puller);
                input = new PilotInput { reachLeft = true };
                Run(arms, puller, door, ref input, 0f, 12);
                Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Surface));
                Run(arms, puller, door, ref input, -3f, 30);
                Assert.That(door.Angle, Is.GreaterThanOrEqualTo(0f).And.LessThan(.45f), "The leaf does not swing into the cat.");
                input = default;
                Run(arms, puller, door, ref input, 0f, 12);
                Object.DestroyImmediate(door.gameObject);
                ActorStage.Body(puller).Controller.enabled = false;

                state.openDoors &= ~bit;
                state.reversedDoors &= ~bit;
                state.doorAngles = System.Array.Empty<float>();
                door = Door(hinge, index);
                // Out of the leaf's way a stroke back pulls the door towards the cat.
                puller = Cat("puller far", 0, Field + new Vector3(.3f, 0, -.4f));
                state.crew = new[] { puller };
                arms = Arms(puller);
                input = new PilotInput { reachLeft = true };
                Run(arms, puller, door, ref input, 0f, 15);
                Assert.That(arms.Holding(true), Is.EqualTo(ArmGrip.Surface), "The paw holds the leaf from further away.");
                Run(arms, puller, door, ref input, -3f, 8);
                Assert.That(door.Angle, Is.GreaterThan(.03f), "A stroke back turns the leaf the other way.");
                Assert.That(LeafZ(door), Is.LessThan(shutZ - .02f), "The leaf swings towards the cat.");
                input = default;
                Run(arms, puller, door, ref input, 0f, 12);
            }
            finally
            {
                state.openDoors = openDoors;
                state.reversedDoors = reversedDoors;
                state.doorAngles = angles;
            }
        }
    }
}
