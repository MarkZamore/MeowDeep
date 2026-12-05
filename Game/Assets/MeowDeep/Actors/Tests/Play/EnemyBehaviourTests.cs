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
            ground.transform.localScale = new Vector3(46f, .4f, 32f);
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, size = ground.transform.localScale,
                    transform = Matrix4x4.Translate(Vector3.down * .2f) }
            };
            data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0), sources,
                new Bounds(Vector3.zero, new Vector3(50f, 5f, 36f)), Vector3.zero, Quaternion.identity);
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

        WatcherBrain Add(EnemyKind kind)
        {
            var body = new GameObject(kind.ToString());
            body.transform.SetParent(root.transform);
            var brain = body.AddComponent<WatcherBrain>();
            brain.Configure(1, kind, Field, kind == EnemyKind.Mimic);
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
            }
        }

        [Test]
        public void ClubOnlyStunsAnEnemyInReachAndCarriesTheTimerThroughAHostChange()
        {
            var brain = Add(EnemyKind.Blind);
            var actor = new CrewMember { id = "guard", position = Field + Vector3.back * 3f };
            var state = new WorldState { crew = new[] { actor } };
            WatcherBrain.StunInFrontOf(actor);
            Assert.AreEqual("Patrol", brain.Mode);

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
        public void AnEnemyLetsAStruckCatStandUpAndPausesBeforeTheNextStrike()
        {
            var brain = Add(EnemyKind.Possessed);
            var actor = new CrewMember { id = "struck", position = Field + Vector3.forward * .72f };
            var state = new WorldState { crew = new[] { actor } };
            int Steps(float seconds) => Mathf.RoundToInt(seconds / .02f);

            // A cat already lying in reach is not bitten.
            actor.reaction = CrewReaction.Ragdoll;
            for (int i = 0; i < Steps(1f); i++) brain.Step(state, .02f);
            Assert.AreNotEqual("Attack", brain.Mode);

            actor.reaction = CrewReaction.Normal;
            brain.Step(state, .02f);
            Assert.AreEqual("Attack", brain.Mode);
            for (int i = 0; i < Steps(ActorTuning.AttackWindup) + 1; i++) brain.Step(state, .02f);

            // The bite knocks the cat down: the enemy waits while it lies and gets up...
            actor.reaction = CrewReaction.Ragdoll;
            for (int i = 0; i < Steps(3f); i++) brain.Step(state, .02f);
            Assert.AreNotEqual("Attack", brain.Mode);
            actor.reaction = CrewReaction.GetUp;
            for (int i = 0; i < Steps(1f); i++) brain.Step(state, .02f);
            Assert.AreNotEqual("Attack", brain.Mode);

            // ...and for the cooldown after it stands.
            actor.reaction = CrewReaction.Normal;
            for (int i = 0; i < Steps(ActorTuning.AttackCooldown) - 2; i++)
            {
                brain.Step(state, .02f);
                Assert.AreNotEqual("Attack", brain.Mode, $"Struck again {i * .02f:0.00} s after standing up");
            }
            for (int i = 0; i < 4 && brain.Mode != "Attack"; i++) brain.Step(state, .02f);
            Assert.AreEqual("Attack", brain.Mode);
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
        public void GolemPatrolsGuardPointsAndHearsDistantNoiseOnlyDuringEscape()
        {
            var brain = Add(EnemyKind.Golem);
            var state = new WorldState();
            for (int i = 0; i < 130; ++i) brain.Step(state, .04f);
            Assert.That(brain.transform.position.x, Is.GreaterThan(Field.x + .4f));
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
    }
}
