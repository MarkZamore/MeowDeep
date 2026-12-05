using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep.Tests
{
    public sealed class EnemyBehaviourTests
    {
        static readonly Vector3 Field = new Vector3(708, 80, 702);
        GameObject root, ground;
        WorldMap previousMap, map;
        NavMeshData data;
        NavMeshDataInstance surface;

        [SetUp]
        public void BuildWalkableRoom()
        {
            previousMap = WorldMap.Current;
            root = new GameObject("Enemy behaviour fixture");
            map = root.AddComponent<WorldMap>();
            map.floor = 5;
            map.patrol = new[] { Field + Vector3.left * 4f, Field + Vector3.left * 8f };
            map.guardPatrol = new[] { Field + Vector3.right * 4f, Field + Vector3.right * 8f };

            ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = Field + Vector3.down * .2f;
            ground.transform.localScale = new Vector3(90f, .4f, 32f);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = ground.transform.localScale,
                    transform = Matrix4x4.Translate(Vector3.down * .2f) }
            };
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(Vector3.zero, new Vector3(94f, 5f, 36f)), Vector3.zero, Quaternion.identity);
            surface = NavMesh.AddNavMeshData(data, Field, Quaternion.identity);
            Physics.SyncTransforms();
            Assert.True(NavMesh.SamplePosition(Field, out _, .4f, NavMesh.AllAreas));
        }

        [TearDown]
        public void RemoveRoom()
        {
            if (surface.valid) surface.Remove();
            if (data) Object.DestroyImmediate(data);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(ground);
            if (previousMap) { previousMap.enabled = false; previousMap.enabled = true; }
        }

        WatcherBrain Add(EnemyKind kind, Vector3? at = null)
        {
            var body = new GameObject(kind.ToString());
            body.transform.SetParent(root.transform);
            var brain = body.AddComponent<WatcherBrain>();
            brain.Configure(1, kind, at ?? Field, kind == EnemyKind.Mimic);
            Physics.SyncTransforms();
            return brain;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CrewMovementStopsAtReplicatedEnemies(bool scout)
        {
            var brain = Add(scout ? EnemyKind.RatKing : EnemyKind.Possessed);
            var snapshot = brain.Capture();
            var obstacle = snapshot.position;
            if (scout)
            {
                obstacle = Field + Vector3.right * 5f;
                snapshot.ratPositions[0] = obstacle;
            }
            brain.RenderReplica(snapshot);
            var actor = new CrewMember { id = "enemy-collision", position = obstacle + Vector3.back * 2f + Vector3.up * .02f };
            var view = ActorStage.Body(actor);
            Physics.SyncTransforms();
            try
            {
                for (int i = 0; i < 60; ++i)
                    CrewMotion.Integrate(actor, new PilotInput { move = Vector2.up }, .02f, view);
                Assert.That(actor.position.z, Is.LessThan(obstacle.z - .1f));
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }

        [Test]
        public void MeleeAttackStartsAtTheExtendedRange()
        {
            var brain = Add(EnemyKind.Possessed);
            var actor = new CrewMember { id = "near-edge", position = brain.transform.position + Vector3.forward * .92f };
            brain.Step(new WorldState { crew = new[] { actor } }, .02f);
            Assert.AreEqual("Attack", brain.Mode);
        }

        [TestCase(EnemyKind.Possessed, "stupid_rat")]
        [TestCase(EnemyKind.Blind, "blind_rat")]
        [TestCase(EnemyKind.Golem, "warden")]
        [TestCase(EnemyKind.Mimic, "mimic")]
        [TestCase(EnemyKind.RatKing, "king_rat")]
        public void SpawnUsesAuthoredRigAndClips(EnemyKind kind, string model)
        {
            var brain = Add(kind);
            var rigs = brain.GetComponentsInChildren<Animator>(true);
            Assert.AreEqual(kind == EnemyKind.RatKing ? 4 : 1, rigs.Length);
            var owner = System.Array.Find(rigs, rig => rig.name == "Enemy_" + model + "(Clone)");
            Assert.NotNull(owner);
            if (kind == EnemyKind.Mimic)
            {
                Assert.False(owner.gameObject.activeInHierarchy);
                brain.WakeMimic("opener");
                brain.Step(new WorldState(), .5f);
            }
            foreach (var rig in rigs)
            {
                Assert.True(rig.gameObject.activeInHierarchy);
                Assert.False(rig.applyRootMotion);
                Assert.AreEqual(5, rig.runtimeAnimatorController.animationClips.Length);
                var mesh = rig.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.NotNull(mesh.sharedMesh);
                Assert.IsNotEmpty(mesh.bones);
                Assert.NotNull(mesh.sharedMaterial.GetTexture("_BaseMap"));
                var thigh = System.Array.Find(mesh.bones, bone => bone.name.EndsWith(".L") &&
                    (bone.name.ToLowerInvariant().Contains("thigh") || bone.name.Contains("FrontUpper")));
                Assert.NotNull(thigh);
                // This fixture sits outside the game camera's frustum.
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                rig.Rebind();
                rig.Update(0f);
                foreach (string state in new[] { "Walk", "Run" })
                {
                    rig.SetFloat("Speed", state == "Run" ? 2f : 1f);
                    rig.SetFloat(EnemyGait.Phase, .1f);
                    rig.Play("Base Layer." + state, 0, 0f);
                    rig.Update(0f);
                    var held = thigh.localRotation;
                    rig.Update(.23f);
                    Assert.Less(Quaternion.Angle(held, thigh.localRotation), .1f, state + " at rest");
                    rig.SetFloat(EnemyGait.Phase, .6f);
                    rig.Update(0f);
                    Assert.Greater(Quaternion.Angle(held, thigh.localRotation), 2f, state + " after half a cycle");
                }
            }
        }

        [TestCase(EnemyKind.Possessed)]
        [TestCase(EnemyKind.Blind)]
        [TestCase(EnemyKind.Mimic)]
        [TestCase(EnemyKind.Golem)]
        [TestCase(EnemyKind.RatKing)]
        public void PatrolPhaseFollowsTravelAndRestoresWithTheEnemy(EnemyKind kind)
        {
            var brain = Add(kind);
            var state = brain.Capture();
            state.disguised = false;
            state.pause = 0f;
            state.gaitPhase = .83f;
            brain.Restore(state);
            var empty = new WorldState();
            var gait = EnemyGait.For(kind);
            float distance = 0f;
            for (int i = 0; i < 80; i++)
            {
                var before = brain.transform.position;
                brain.Step(empty, i % 2 == 0 ? .025f : .05f);
                distance += ActorTuning.Horizontal(brain.transform.position - before).magnitude;
            }
            Assert.Greater(distance, 1f);
            var saved = brain.Capture();
            Assert.That(saved.gaitPhase, Is.EqualTo(gait.Advance(.83f, distance, false)).Within(.0001f));
            for (int i = 0; i < saved.ratPositions.Length; i++)
                Assert.Less(Vector3.Distance(saved.ratPositions[i], brain.transform.Find("Крыса " + (i + 1)).position), .001f);
            saved.position += Vector3.right * 4f;
            brain.RenderReplica(saved);
            Assert.AreEqual(saved.gaitPhase, brain.Capture().gaitPhase);
            brain.Restore(saved);
            Assert.AreEqual(saved.gaitPhase, brain.Capture().gaitPhase);
        }

        [Test]
        public void ClubOnlyStunsAnEnemyInReachAndCarriesTheTimerThroughAHostChange()
        {
            var brain = Add(EnemyKind.Blind);
            var actor = new CrewMember { id = "guard", position = Field + Vector3.back * 4.2f };
            var state = new WorldState { crew = new[] { actor } };
            WatcherBrain.StunInFrontOf(actor);
            Assert.AreEqual("Patrol", brain.Mode, "Out of the club's reach.");

            actor.position = Field + Vector3.back * 1.55f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(root.transform);
            wall.transform.position = Field + new Vector3(0f, .7f, -.8f);
            wall.transform.localScale = new Vector3(2f, 2f, .1f);
            Physics.SyncTransforms();
            WatcherBrain.StunInFrontOf(actor);
            Assert.AreEqual("Patrol", brain.Mode);

            wall.SetActive(false);
            WatcherBrain.StunInFrontOf(actor);
            Assert.AreEqual("Stunned", brain.Mode);
            var position = brain.transform.position;
            brain.Hear(Field, 99f, true);
            brain.Step(state, 1f);
            var saved = brain.Capture();
            Assert.AreEqual("Stunned", saved.mode);
            Assert.That(saved.stunRemaining, Is.EqualTo(1.5f).Within(.01f));
            Assert.AreEqual(position, brain.transform.position);

            brain.Step(state, 2f);
            Assert.AreEqual("Investigate", brain.Mode);
            brain.Restore(saved);
            brain.Step(state, 1f);
            Assert.AreEqual("Stunned", brain.Mode);
            brain.Step(state, .6f);
            Assert.AreEqual("Investigate", brain.Mode);
        }

        [Test]
        public void BlindIgnoresSightAndKeyButTracksAudibleNoiseAndUnobstructedProximity()
        {
            var brain = Add(EnemyKind.Blind);
            var actor = new CrewMember { id = "carrier", position = Field + Vector3.forward * 4f };
            var state = new WorldState { crew = new[] { actor }, items = new[] { new Relic { id = 6, owner = actor.id, active = true } } };
            var far = brain.Inspect(actor);
            Assert.False(far.sees);
            Assert.False(far.nearby);
            brain.Step(state, 1f);
            Assert.AreEqual("Patrol", brain.Mode);
            brain.Hear(actor.position, 5f, false);
            Assert.AreEqual("Investigate", brain.Mode);
            Assert.AreEqual(actor.position, brain.Capture().clue);
            actor.position = Field + Vector3.back * 1.7f;
            Assert.True(brain.Inspect(actor).nearby);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(root.transform);
            wall.transform.position = Field + Vector3.back * .85f + Vector3.up;
            wall.transform.localScale = new Vector3(2f, 2f, .1f);
            Physics.SyncTransforms();
            Assert.False(brain.Inspect(actor).nearby);
        }

        [Test]
        public void DisguisedMimicWaitsThroughSightNoiseAndContactUntilOpened()
        {
            var brain = Add(EnemyKind.Mimic);
            var actor = new CrewMember { id = "opener", position = Field + Vector3.forward * .72f };
            var state = new WorldState { crew = new[] { actor } };
            var start = brain.transform.position;
            brain.Hear(start, 12f, true);
            brain.Step(state, 1f);
            Assert.AreEqual(start, brain.transform.position);
            Assert.False(brain.Inspect(actor).sees);
            Assert.False(brain.GetComponent<CharacterController>().enabled);
            Assert.AreEqual("Patrol", brain.Mode);
            brain.WakeMimic(actor.id);
            Assert.False(brain.Disguised);
            Assert.That(brain.Capture().revealIn, Is.EqualTo(.5f));
            brain.Step(state, .49f);
            Assert.False(brain.GetComponent<CharacterController>().enabled);
            Assert.AreEqual(start, brain.transform.position);
            brain.Step(state, .01f);
            Assert.True(brain.GetComponent<CharacterController>().enabled);
            Assert.That(brain.Capture().revealIn, Is.Zero);
            brain.Step(state, .02f);
            Assert.AreEqual("Attack", brain.Mode);
        }

        [Test]
        public void AnEnemyNeverStrikesACatOnTheGroundAndGivesItsGraceToRunAfterItStands()
        {
            var brain = Add(EnemyKind.Possessed);
            var actor = new CrewMember { id = "struck", position = Field + Vector3.forward * .72f };
            var state = new WorldState { crew = new[] { actor } };
            var profile = ActorTuning.Enemy(EnemyKind.Possessed);
            int Steps(float seconds) => Mathf.RoundToInt(seconds / .02f);
            // The host keeps a cat on the ground protected, and counts its grace down once it stands.
            void Tick(float seconds)
            {
                for (int i = 0; i < Steps(seconds); i++)
                {
                    if (actor.KnockedDown) actor.biteProtection = Mathf.Max(actor.biteProtection, ActorTuning.GetUpGrace);
                    else actor.biteProtection = Mathf.Max(0f, actor.biteProtection - .02f);
                    bool striking = brain.Mode == "Attack";
                    brain.Step(state, .02f);
                    Assert.False(!striking && brain.Mode == "Attack" && (actor.KnockedDown || actor.biteProtection > 0f),
                        $"Struck while {actor.reaction} with {actor.biteProtection:0.00} s of grace");
                }
            }

            // A cat already lying in reach is not bitten.
            actor.reaction = CrewReaction.Ragdoll;
            Tick(1f);
            actor.reaction = CrewReaction.Normal;
            Tick(ActorTuning.GetUpGrace + .1f);
            Assert.AreEqual("Attack", brain.Mode, "A standing cat without grace is struck.");
            Tick(profile.windup + .04f);

            // The blow knocks the cat down: the enemy pauses over it, leaves it alone while it lies and gets up...
            actor.reaction = CrewReaction.Ragdoll;
            Tick(3f);
            actor.reaction = CrewReaction.GetUp;
            Tick(1f);
            // ...and for the grace after it stands.
            actor.reaction = CrewReaction.Normal;
            Tick(ActorTuning.GetUpGrace - .1f);
            Assert.AreNotEqual("Attack", brain.Mode);
            Tick(.4f);
            Assert.AreEqual("Attack", brain.Mode);
        }

        [Test]
        public void ABiteSparesACatOnTheGroundOrWithinItsGrace()
        {
            var actor = new CrewMember { id = "cat", reaction = CrewReaction.Ragdoll };
            Assert.True(actor.KnockedDown);
            actor.reaction = CrewReaction.GetUp;
            Assert.True(actor.KnockedDown);
            actor.reaction = CrewReaction.Hit;
            Assert.False(actor.KnockedDown, "A stagger on the feet is no knock-down.");
            actor.hp = 0;
            actor.reaction = CrewReaction.Ragdoll;
            Assert.False(actor.KnockedDown);
        }

        [Test]
        public void ASearchingEnemyKeepsItsHeadingWhileTheLookAroundClipPlays()
        {
            var brain = Add(EnemyKind.Possessed);
            var before = brain.transform.rotation;
            brain.Hear(brain.transform.position, 3f, false);
            var emptyRoom = new WorldState();
            brain.Step(emptyRoom, .02f);
            Assert.AreEqual("Search", brain.Mode);
            brain.Step(emptyRoom, .6f);
            Assert.AreEqual("Search", brain.Mode);
            Assert.That(Quaternion.Angle(before, brain.transform.rotation), Is.Zero.Within(.001f));
        }

        [Test]
        public void GolemPatrolsTheFloorsPointsAndHearsDistantNoiseOnlyDuringEscape()
        {
            var brain = Add(EnemyKind.Golem);
            var state = new WorldState();
            for (int i = 0; i < 130; ++i) brain.Step(state, .04f);
            Assert.That(brain.transform.position.x, Is.LessThan(Field.x - .4f), "No longer posted by the way out.");
            var source = brain.transform.position + Vector3.forward * 5.5f;
            brain.Hear(source, 4f, false);
            Assert.AreEqual("Patrol", brain.Mode);
            brain.Hear(source, 4f, true);
            Assert.AreEqual("Investigate", brain.Mode);
            Assert.AreEqual(source, brain.Capture().clue);
        }

        [Test]
        public void TheKingInvestigatesTheReportedPositionAfterTheScoutHasReturned()
        {
            var brain = Add(EnemyKind.RatKing);
            var initial = brain.Capture();
            var witness = brain.transform.position + Vector3.right * 3f;
            initial.ratPositions[2] = witness;
            brain.Restore(initial);
            brain.Hear(brain.transform.position, 4f, false);
            var actor = new CrewMember { id = "intruder", position = witness };
            var state = new WorldState { crew = new[] { actor } };
            brain.Step(state, .02f);
            Assert.AreEqual(actor.id, brain.Capture().ratScouts[2].witness);
            Assert.That(brain.Capture().markedPlayer, Is.Empty);
            actor.position = Field + Vector3.right * 16f;
            for (int i = 0; i < 100 && string.IsNullOrEmpty(brain.Capture().markedPlayer); i++) brain.Step(state, .04f);
            var saved = brain.Capture();
            Assert.AreEqual(actor.id, saved.markedPlayer);
            Assert.AreEqual(witness, saved.clue, "The king checks the point the rat saw.");
        }

        // Runs a cat straight away from the enemy at `speed` and returns the seconds until the enemy strikes, or
        // infinity if it never does within `limit` seconds.
        static float ChaseOnFoot(WatcherBrain brain, CrewMember actor, WorldState state, Vector3 heading, float speed,
            float limit)
        {
            for (float time = 0f; time < limit; time += .02f)
            {
                actor.position += heading * speed * .02f;
                actor.yaw = Quaternion.LookRotation(heading).eulerAngles.y;
                brain.Step(state, .02f);
                if (brain.Mode == "Attack") return time;
            }
            return float.PositiveInfinity;
        }

        // A lane of patrol points along the floor, so that the leash does not end a chase that runs along it.
        static Vector3[] Lane()
        {
            var points = new Vector3[9];
            for (int i = 0; i < points.Length; i++) points[i] = Field + Vector3.right * (-38f + i * 10f);
            return points;
        }

        WatcherBrain Chaser(EnemyKind kind, CrewMember actor, WorldState state, Vector3? at = null)
        {
            var brain = Add(kind, at);
            if (kind == EnemyKind.Mimic) { brain.WakeMimic(actor.id); brain.Step(state, .6f); }
            // The cat stands in plain sight long enough to be recognised, out of reach.
            brain.transform.rotation = Quaternion.LookRotation(ActorTuning.Horizontal(actor.position - brain.transform.position));
            for (int i = 0; i < 100 && brain.Mode != "Chase"; i++) brain.Step(state, .02f);
            Assert.AreEqual("Chase", brain.Mode, kind.ToString());
            return brain;
        }

        [TestCase(EnemyKind.Possessed)]
        [TestCase(EnemyKind.Golem)]
        [TestCase(EnemyKind.RatKing)]
        public void AWalkingCatOutpacesASlowEnemy(EnemyKind kind)
        {
            map.patrol = Lane();
            var start = Field + Vector3.left * 38f;
            var actor = new CrewMember { id = "runner", position = start + Vector3.right * 3.2f };
            var state = new WorldState { crew = new[] { actor } };
            var brain = Chaser(kind, actor, state, start);
            float gap = Vector3.Distance(actor.position, brain.transform.position);
            Assert.That(ChaseOnFoot(brain, actor, state, Vector3.right, ActorTuning.WalkSpeed, 11f), Is.EqualTo(float.PositiveInfinity));
            Assert.Greater(Vector3.Distance(actor.position, brain.transform.position), gap + 1f, "The enemy falls behind.");
        }

        [Test]
        public void AMimicRunsDownAWalkingCatButPantsAfterItsBurst()
        {
            map.patrol = Lane();
            var start = Field + Vector3.left * 38f;
            var actor = new CrewMember { id = "walker", position = start + Vector3.right * 3.2f };
            var state = new WorldState { crew = new[] { actor } };
            var brain = Chaser(EnemyKind.Mimic, actor, state, start);
            Assert.That(ChaseOnFoot(brain, actor, state, Vector3.right, ActorTuning.WalkSpeed, 4f), Is.LessThan(4f),
                "From a mimic a walk is no escape.");

            var profile = ActorTuning.Enemy(EnemyKind.Mimic);
            Assert.Greater(profile.pursuit, ActorTuning.WalkSpeed);
            Assert.Less(profile.pursuit, ActorTuning.SprintSpeed);
            Assert.Less(profile.windedSpeed, ActorTuning.WalkSpeed);
            var other = start + Vector3.forward * 6f;
            var runner = new CrewMember { id = "runner", position = other + Vector3.right * 3f };
            var open = new WorldState { crew = new[] { runner } };
            var second = Chaser(EnemyKind.Mimic, runner, open, other);
            for (float time = 0f; time < profile.burst + .2f && !second.Winded; time += .02f)
            {
                runner.position = second.transform.position + Vector3.right * 3f;
                second.Step(open, .02f);
            }
            Assert.True(second.Winded, "A mimic runs out of breath after its burst.");
        }

        [Test]
        public void AChaseThatLeavesThePatrolBehindIsGivenUpAndTheEnemyWalksBackCalm()
        {
            var actor = new CrewMember { id = "bait", position = Field + Vector3.right * 3.2f };
            var state = new WorldState { crew = new[] { actor } };
            var brain = Chaser(EnemyKind.Possessed, actor, state);
            var leash = ActorTuning.Enemy(EnemyKind.Possessed).leash;
            // The cat stays just ahead and in sight, leading the rat away from its points on the left.
            for (float time = 0f; time < 12f && brain.Mode == "Chase"; time += .02f)
            {
                actor.position = brain.transform.position + Vector3.right * 2.4f;
                brain.Step(state, .02f);
            }
            Assert.AreEqual("Patrol", brain.Mode);
            Assert.True(brain.Calm);
            Assert.That(brain.transform.position.x - (Field.x - 4f), Is.InRange(leash - .5f, leash + .5f));
            brain.Hear(brain.transform.position, 20f, false);
            Assert.AreEqual("Patrol", brain.Mode, "Deaf while it walks back.");
            actor.position = brain.transform.position + Vector3.right * 2.4f;
            for (int i = 0; i < 75; i++) brain.Step(state, .02f);
            Assert.AreEqual("Patrol", brain.Mode, "Blind beyond arm's length while it walks back.");
            Assert.Less(brain.transform.position.x, Field.x - 4f + leash, "Back towards its rooms.");
        }

        [Test]
        public void ANoiseOutsideThePatrolDoesNotDrawTheEnemyOut()
        {
            var brain = Add(EnemyKind.Blind);
            brain.Hear(Field + Vector3.right * 9f, 30f, false);
            Assert.AreEqual("Patrol", brain.Mode);
            brain.Hear(Field + Vector3.left * 9f, 30f, false);
            Assert.AreEqual("Investigate", brain.Mode);
        }

        [Test]
        public void TheClubReachesAMimicBelowTheSwingButNotThroughAWall()
        {
            var brain = Add(EnemyKind.Mimic);
            var actor = new CrewMember { id = "swinger", position = Field + Vector3.back * 2.6f };
            var state = new WorldState { crew = new[] { actor } };
            brain.WakeMimic("opener");
            brain.Step(state, .6f);
            Assert.False(brain.Disguised);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(root.transform);
            wall.transform.position = Field + new Vector3(0f, .7f, -1.2f);
            wall.transform.localScale = new Vector3(3f, 3f, .1f);
            Physics.SyncTransforms();
            Assert.False(WatcherBrain.StunInFrontOf(actor), "Not through a wall.");
            wall.SetActive(false);
            Physics.SyncTransforms();
            Assert.True(WatcherBrain.StunInFrontOf(actor), "The swing passes over the small body but still lands.");
            Assert.AreEqual("Stunned", brain.Mode);
        }
    }
}
