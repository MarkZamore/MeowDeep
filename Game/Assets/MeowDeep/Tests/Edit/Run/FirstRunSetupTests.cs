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
        public void ClubRestsInTheLowerRightAndTheBlowCrossesTowardsTheCrosshair()
        {
            var scale = Vector3.one * (LootKinds.ItemScale * .5f * ClubView.Scale);
            ClubView.Pose(-1f, scale, out var rest, out var restTilt);
            Vector3 Head(Vector3 origin, Quaternion tilt) => origin + tilt * Vector3.Scale(scale, new Vector3(0, .2f, 0));
            Vector3 Grip(Vector3 origin, Quaternion tilt) => origin + tilt * Vector3.Scale(scale, ClubView.Grip);
            Assert.Less(Vector3.Distance(Grip(rest, restTilt), ClubView.RestGrip), 1e-4f, "the club turns about its grip");
            var head = Head(rest, restTilt);
            Assert.Greater(head.x, 0f, "the head rests right of the crosshair");
            Assert.Less(head.y, 0f, "and below it");
            Assert.Greater(Vector3.Distance(Grip(rest, restTilt), head), .4f, "the club is about half a metre long");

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
