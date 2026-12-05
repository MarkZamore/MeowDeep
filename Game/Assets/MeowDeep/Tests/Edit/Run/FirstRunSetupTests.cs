using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class FirstRunSetupTests
    {
        [TestCase("NVIDIA GeForce RTX 3060", 12288, true)]
        [TestCase("NVIDIA GeForce GTX 1050", 2048, true)]
        [TestCase("AMD Radeon RX 6600", 8176, true)]
        [TestCase("Intel(R) Arc(TM) A750 Graphics", 8096, true)]
        [TestCase("NVIDIA GeForce GT 710", 1024, false)]
        [TestCase("Intel(R) UHD Graphics 620", 2048, false)]
        [TestCase("Intel(R) Iris(R) Xe Graphics", 4096, false)]
        [TestCase("AMD Radeon(TM) Graphics", 2048, false)]
        [TestCase("AMD Radeon 780M Graphics", 4096, false)]
        [TestCase("AMD Radeon(TM) Vega 8 Graphics", 2048, false)]
        [TestCase("Microsoft Basic Render Driver", 0, false)]
        public void MistIsSuggestedOnlyForDiscreteCardsWithEnoughMemory(string device, int memoryMb, bool suggested) =>
            Assert.AreEqual(suggested, MachineCheck.SuggestMistFor(device, memoryMb), device);

        [TestCase(2, false)]
        [TestCase(3, false)]
        [TestCase(4, true)]
        [TestCase(16, true)]
        public void SpatialSoundNeedsFourThreads(int threads, bool suggested) =>
            Assert.AreEqual(suggested, MachineCheck.SuggestSpatialFor(threads));

        [Test]
        public void ClubStandsUprightAtTheRightAndTheBlowCrossesTowardsTheCrosshair()
        {
            var scale = Vector3.one * (LootKinds.ItemScale * .5f * ClubView.Scale);
            ClubView.Pose(-1f, scale, out var rest, out var restTilt);
            Vector3 Head(Vector3 origin, Quaternion tilt) => origin + tilt * Vector3.Scale(scale, new Vector3(0, .2f, 0));
            Vector3 Grip(Vector3 origin, Quaternion tilt) => origin + tilt * Vector3.Scale(scale, ClubView.Grip);
            Assert.Less(Vector3.Distance(Grip(rest, restTilt), ClubView.RestGrip), 1e-4f, "the club turns about its grip");
            var head = Head(rest, restTilt);
            Assert.Greater(head.x, 0f, "the head rests right of the crosshair");
            Assert.Less(head.y, 0f, "and below it");
            Assert.Greater(Vector3.Distance(Grip(rest, restTilt), head), .3f, "the club is long in the paw");

            // On a 16:9 screen: the paw holds it below the frame, the head stands at the right about level with the
            // crosshair, and the club looks upright.
            float tanY = Mathf.Tan(ActorTuning.PlayerFieldOfView * .5f * Mathf.Deg2Rad), tanX = tanY * 16f / 9f;
            Vector2 OnScreen(Vector3 p) => new Vector2(p.x / (p.z * tanX), p.y / (p.z * tanY));
            Assert.Less(OnScreen(ClubView.RestGrip).y, -1f, "the grip is below the frame");
            var tip = OnScreen(head);
            Assert.That(tip.x, Is.InRange(.45f, .85f), "the head is at the right, clear of the crosshair");
            Assert.That(tip.y, Is.InRange(-.4f, .1f), "the head reaches about the middle of the height");
            var axis = restTilt * Vector3.up;
            Assert.Less(Mathf.Abs(Mathf.Atan2(axis.x, axis.y) * Mathf.Rad2Deg), 20f, "the club stands upright");

            ClubView.Pose(.07f, scale, out var raised, out var raisedTilt);
            Assert.Greater(Head(raised, raisedTilt).y, head.y, "the wind-up lifts the head");
            ClubView.Pose(.2f, scale, out var struck, out var struckTilt);
            var blow = Head(struck, struckTilt);
            Assert.Less(blow.x, head.x, "the blow sweeps towards the middle of the view");
            Assert.Less(blow.y, Head(raised, raisedTilt).y, "and down");
            Assert.Greater(blow.z, head.z, "and away from the eyes");

            ClubView.Pose(ClubView.Length - .001f, scale, out var back, out var backTilt);
            Assert.Less(Vector3.Distance(back, rest), .002f, "the swing ends at rest");
            Assert.Less(Quaternion.Angle(backTilt, restTilt), .5f);
            Assert.Less(ClubView.Length, ActorTuning.ClubRecovery);
        }
    }
}
