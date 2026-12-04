using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    // A plank over a deep pit of the floor, on a test field far from the map. Physics stands still, so each pose is
    // judged as it is set: a swallowed prop goes back to its start on the host.
    public sealed class PitPropTests
    {
        static readonly Vector3 Field = new Vector3(-820, 140, -760);
        readonly List<Object> created = new List<Object>();
        WorldMap previousMap;
        SimulationMode savedMode;
        PhysicsProp plank;

        [SetUp]
        public void Prepare()
        {
            previousMap = WorldMap.Current;
            savedMode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            var map = Make(new GameObject("Pit fixture")).AddComponent<WorldMap>();
            // A 4 m pit between two banks, with the volume of the pit 4.5 m down at its bottom, like the floor art.
            var pit = Make(new GameObject("Pit"));
            pit.transform.position = Field + new Vector3(0, -4.8f, 0);
            var volume = pit.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            volume.size = new Vector3(4f, .5f, 4f);
            map.pits = new Collider[] { volume };
            var board = Make(new GameObject("Plank"));
            board.transform.position = Field + new Vector3(-5f, 0, 0);
            var shape = board.AddComponent<BoxCollider>();
            shape.size = new Vector3(.62f, .14f, 6f);
            shape.center = new Vector3(0, .07f, 0);
            board.AddComponent<Rigidbody>();
            plank = board.AddComponent<PhysicsProp>();
            plank.Beam = true;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Restore()
        {
            Physics.simulationMode = savedMode;
            foreach (var item in created) if (item) Object.DestroyImmediate(item);
            created.Clear();
            if (previousMap) previousMap.enabled = false;
            if (previousMap) previousMap.enabled = true;
        }

        [UnityTest]
        public IEnumerator PlankAcrossThePitStays()
        {
            yield return Pose(Field + new Vector3(0, .01f, 0), Quaternion.Euler(0, 90, 0));
            Assert.IsFalse(plank.Swallowed, "A plank laid over the pit is a bridge.");
        }

        [UnityTest]
        public IEnumerator PlankWedgedOnItsEdgeReturnsToStart()
        {
            // Nearly upright between the walls: its centre stays 1 m down and its lower end far above the volume.
            yield return Pose(Field + new Vector3(.8f, -1f, 0), Quaternion.Euler(-70, 90, 0));
            Assert.IsTrue(plank.Swallowed, "A wedged plank comes back.");
        }

        [UnityTest]
        public IEnumerator PlankSlippingAgainstThePitWallReturnsToStart()
        {
            // Tipped off the west bank: its lower end rubs the wall, a little outside the volume's footprint.
            yield return Pose(Field + new Vector3(-4.85f, -.43f, 0), Quaternion.Euler(20, 90, 0));
            Assert.IsTrue(plank.Swallowed, "A plank slipping in comes back.");
        }

        IEnumerator Pose(Vector3 position, Quaternion rotation)
        {
            plank.Body.position = position;
            plank.Body.rotation = rotation;
            plank.transform.SetPositionAndRotation(position, rotation);
            Physics.SyncTransforms();
            yield return null;
        }

        GameObject Make(GameObject item)
        {
            created.Add(item);
            return item;
        }
    }
}
