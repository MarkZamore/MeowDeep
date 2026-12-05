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
            swarm = new RatSwarm(king.transform);
            swarm.Place();
            swarm.CopyPositionsTo(points);
        }

        [TearDown]
        public void Close()
        {
            if (king) UnityEngine.Object.DestroyImmediate(king);
            if (instance.valid) instance.Remove();
            if (nav) UnityEngine.Object.DestroyImmediate(nav);
        }

        [Test]
        public void ThreeRatsFollowAcrossTheBendWithoutCuttingThroughTheWall()
        {
            Assert.AreEqual(3, king.transform.childCount);
            king.transform.SetPositionAndRotation(field + new Vector3(7, 0, 6), Quaternion.Euler(0, 90, 0));
            var previous = new Vector3[RatSwarm.Count];
            for (int step = 0; step < 150; ++step)
            {
                Array.Copy(points, previous, RatSwarm.Count);
                swarm.Tick(Array.Empty<CrewMember>(), .04f);
                swarm.CopyPositionsTo(points);
                for (int i = 0; i < RatSwarm.Count; ++i)
                {
                    Assert.That(Vector3.Distance(previous[i], points[i]), Is.LessThan(.18f));
                    Vector3 local = points[i] - field;
                    Assert.False(local.x > 1.55f && local.z < 4.45f);
                    Assert.That(Vector3.Distance(points[i], king.transform.GetChild(i).position), Is.LessThan(.001f));
                }
            }
            foreach (var rat in points)
                Assert.That(Vector3.Distance(rat, king.transform.position), Is.LessThan(2f));
        }

        [Test]
        public void RatTouchIsAttributedOnceAndCanBeReenteredAfterHostRestoration()
        {
            var member = new CrewMember { id = "guest", position = points[0] };
            var crew = new[] { member };
            Assert.AreEqual(member.id, swarm.Tick(crew, 0));
            Assert.IsNull(swarm.Tick(crew, 0));
            swarm.SetPositions(points);
            swarm.PrimeContacts(crew);
            Assert.IsNull(swarm.Tick(crew, 0));
            member.position = field + Vector3.up * 2f;
            Assert.IsNull(swarm.Tick(crew, 0));
            member.position = points[1];
            Assert.AreEqual(member.id, swarm.Tick(crew, 0));
        }
    }
}
