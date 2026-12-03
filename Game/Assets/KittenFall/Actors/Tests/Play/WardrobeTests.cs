using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class WardrobeTests
    {
        [UnityTest]
        public IEnumerator WardrobeTurnsTheDrawnCatTowardsItsCamera()
        {
            var session = Expedition.I;
            ScreenCinema.Cancel();
            session.Leave();
            yield return null;
            session.Solo();
            float deadline = Time.realtimeSinceStartup + 25;
            while (!WorldMap.Current || WorldMap.Current.floor != 0 || !ActorStage.PlayerCamera || session.State.transitioning)
            {
                Assert.Less(Time.realtimeSinceStartup, deadline);
                yield return null;
            }
            try
            {
                var member = session.State.Find(session.LocalId);
                var wardrobe = WorldMap.Current.color;
                // Walk onto the tile facing the wardrobe, away from the camera on the room side.
                float towardsWardrobe = Quaternion.LookRotation(new Vector3(wardrobe.x, 0, wardrobe.z)).eulerAngles.y;
                ActorStage.Face(towardsWardrobe);
                member.yaw = towardsWardrobe;
                member.position = wardrobe + Vector3.up * .05f;
                member.velocity = Vector3.zero;
                while (!GameScreen.WardrobeOpen)
                {
                    Assert.Less(Time.realtimeSinceStartup, deadline + 10);
                    yield return null;
                }
                yield return new WaitForSeconds(.6f);
                var body = ActorStage.Body(member);
                var toCamera = ActorStage.PlayerCamera.transform.position - body.transform.position;
                toCamera.y = 0;
                Assert.Greater(Vector3.Dot(body.transform.forward, toCamera.normalized), .9f, "The cat must face the wardrobe camera.");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(member.yaw, towardsWardrobe)), Is.LessThan(1f),
                    "Only the drawn body turns: the cat still faces the wardrobe.");
                session.ChooseColor(4);
                Assert.AreEqual(4, member.color);
            }
            finally { session.Leave(); }
            yield return null;
        }
    }
}
