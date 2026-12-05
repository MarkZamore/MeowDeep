using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace MeowDeep.Tests
{
    public sealed class RatSwarmTests
    {
        static readonly Vector3 field = new Vector3(750, 120, 750);
        GameObject king;
        RatSwarm swarm;
        NavMeshData nav;
        NavMeshDataInstance instance;
        readonly Vector3[] points = new Vector3[RatSwarm.Count];

        static NavMeshBuildSource Floor(Vector3 center, Vector3 size) => new NavMeshBuildSource
        {
            shape = NavMeshBuildSourceShape.Box,
            transform = Matrix4x4.Translate(center),
            size = size
        };

        [SetUp]
        public void BuildBentCorridor()
        {
            var floors = new List<NavMeshBuildSource>
            {
                Floor(new Vector3(0, -.1f, 2), new Vector3(3, .2f, 11)),
                Floor(new Vector3(4, -.1f, 6), new Vector3(9, .2f, 3))
            };
            var settings = NavMesh.GetSettingsByIndex(0);
            nav = new NavMeshData(settings.agentTypeID);
            Assert.True(NavMeshBuilder.UpdateNavMeshData(nav, settings, floors, new Bounds(Vector3.zero, Vector3.one * 30)));
            instance = NavMesh.AddNavMeshData(nav, field, Quaternion.identity);
            king = new GameObject("Rat king");
            king.transform.position = field;
            swarm = new RatSwarm(king.transform, new[]
            {
                field + new Vector3(0, 0, 3), field + new Vector3(6, 0, 6), field + new Vector3(.4f, 0, -1.5f)
            });
            swarm.Place();
            Points();
        }

        [TearDown]
        public void Close()
        {
            if (king) UnityEngine.Object.DestroyImmediate(king);
            if (instance.valid) instance.Remove();
            if (nav) UnityEngine.Object.DestroyImmediate(nav);
        }

        WatcherState Checkpoint()
        {
            var state = new WatcherState();
            swarm.Capture(state);
            return state;
        }

        void Points() => Array.Copy(Checkpoint().ratPositions, points, points.Length);

        [Test]
        public void ThreeRatsWalkTheirOwnRoutesWithoutCuttingThroughTheWall()
        {
            Assert.AreEqual(3, king.transform.childCount);
            king.transform.SetPositionAndRotation(field + new Vector3(7, 0, 6), Quaternion.Euler(0, 90, 0));
            var previous = new Vector3[RatSwarm.Count];
            var distance = new float[RatSwarm.Count];
            for (int step = 0; step < 150; ++step)
            {
                Array.Copy(points, previous, RatSwarm.Count);
                swarm.Tick(Array.Empty<CrewMember>(), .04f, out _);
                Points();
                for (int i = 0; i < RatSwarm.Count; ++i)
                {
                    float stepLength = Vector3.Distance(previous[i], points[i]);
                    distance[i] += stepLength;
                    Assert.That(stepLength, Is.LessThan(.18f));
                    Vector3 local = points[i] - field;
                    Assert.False(local.x > 1.55f && local.z < 4.45f);
                    Assert.That(Vector3.Distance(points[i], king.transform.GetChild(i).position), Is.LessThan(.001f));
                }
            }
            Assert.That(distance, Has.All.GreaterThan(4f));
        }

        [Test]
        public void ScoutsWaitForOverheadSceneryToClearBeforeWalkingThrough()
        {
            var checkpoint = Checkpoint();
            var start = field + Vector3.forward * 2f;
            checkpoint.ratPositions[0] = start;
            checkpoint.ratScouts[0].patrol = -1;
            swarm.Apply(checkpoint, true);
            var obstacle = new GameObject("Overhead stone");
            try
            {
                obstacle.transform.position = field + new Vector3(0f, .72f, 2.55f);
                obstacle.AddComponent<BoxCollider>().size = new Vector3(2.9f, .26f, .16f);
                Physics.SyncTransforms();
                for (int i = 0; i < 30; i++) swarm.Tick(Array.Empty<CrewMember>(), .02f, out _);
                Assert.That(Checkpoint().ratPositions[0].z - start.z, Is.InRange(.1f, .35f));
                obstacle.SetActive(false);
                Physics.SyncTransforms();
                for (int i = 0; i < 25; i++) swarm.Tick(Array.Empty<CrewMember>(), .02f, out _);
                Assert.That(Checkpoint().ratPositions[0].z - start.z, Is.GreaterThan(.9f));
            }
            finally { UnityEngine.Object.DestroyImmediate(obstacle); }
        }

        [Test]
        public void StunClearsTheReportAndSurvivesHostRestoration()
        {
            var checkpoint = Checkpoint();
            checkpoint.ratPositions[0] = field + new Vector3(0, 0, 4);
            swarm.Apply(checkpoint, true);
            var crew = new[] { new CrewMember { id = "guest", position = checkpoint.ratPositions[0] } };
            Assert.IsNull(swarm.Tick(crew, .02f, out _));
            var pending = Checkpoint();
            Assert.AreEqual("guest", pending.ratScouts[0].witness);
            swarm.Apply(pending, true);
            var hit = king.transform.GetChild(0).GetComponent<Collider>();
            Assert.True(swarm.TryStun(hit));
            var stunned = Checkpoint();
            Assert.IsNull(stunned.ratScouts[0].witness);
            Assert.That(stunned.ratScouts[0].stunned, Is.EqualTo(ActorTuning.ClubStun));
            swarm.Apply(stunned, true);
            for (int i = 0; i < 60; i++) swarm.Tick(crew, .04f, out _);
            Assert.IsNull(Checkpoint().ratScouts[0].witness);
            Assert.AreEqual(stunned.ratPositions[0], Checkpoint().ratPositions[0]);
            swarm.Tick(crew, .2f, out _);
            Assert.IsNull(Checkpoint().ratScouts[0].witness);
            crew[0].position = field + new Vector3(-6, 0, 0);
            for (int i = 0; i < 30; i++) swarm.Tick(crew, .04f, out _);
            Assert.That(Vector3.Distance(stunned.ratPositions[0], Checkpoint().ratPositions[0]), Is.GreaterThan(.5f));
        }
    }
}
