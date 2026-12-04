using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class MerchantDialogueTests
    {
        [Test] public void EveryAuthoredLineIsAvailableWithoutImmediateRepeats()
        {
            var dialogue = new MerchantDialogue();
            var all = new HashSet<string>();
            foreach (MerchantCue cue in System.Enum.GetValues(typeof(MerchantCue)))
            for (int floor = 0; floor <= 4; floor++)
            {
                if (floor == 0 && cue == MerchantCue.Greet) continue;
                var lines = new HashSet<string>();
                string previous = null;
                for (int i = 0; i < 200; i++)
                {
                    var text = dialogue.Pick(floor, cue);
                    Assert.AreNotEqual(previous, text);
                    previous = text;
                    lines.Add(text);
                }
                Assert.AreEqual(cue == MerchantCue.Greet ? 3 : 5, lines.Count);
                all.UnionWith(lines);
            }
            Assert.AreEqual(41, all.Count);
        }

        [Test] public void EveryLineHasItsOwnRecordedTake()
        {
            var dialogue = new MerchantDialogue();
            var voices = new Dictionary<string, string>();
            foreach (MerchantCue cue in System.Enum.GetValues(typeof(MerchantCue)))
            for (int floor = 0; floor <= 4; floor++)
            for (int i = 0; i < 200; i++)
            {
                var text = dialogue.Pick(floor, cue, out string voice);
                if (text == null) { Assert.IsNull(voice); continue; }
                if (voices.TryGetValue(voice, out var known)) Assert.AreEqual(known, text, voice);
                else voices[voice] = text;
            }
            // Shared rat lines are recorded once per floor rat.
            Assert.AreEqual(62, voices.Count);
            foreach (var voice in voices.Keys)
            {
                var clip = Resources.Load<AudioClip>("MeowAudio/" + voice);
                Assert.NotNull(clip, voice);
                Assert.Greater(clip.length, .5f, voice);
            }
        }

        [Test] public void GreetingRearmsOnlyAfterTwentyContinuousSecondsAway()
        {
            var visit = new MerchantVisit();
            Assert.True(visit.Observe(true, true, 0));
            Assert.False(visit.Observe(true, true, 30));
            Assert.False(visit.Observe(false, true, 31));
            Assert.False(visit.Observe(true, true, 50));
            Assert.False(visit.Observe(false, true, 51));
            Assert.False(visit.Observe(true, false, 71));
            Assert.True(visit.Observe(true, true, 72));
            visit.Addressed();
            Assert.False(visit.Observe(true, true, 100));
        }

        [Test] public void OwnDeskIsTransparentButASecondSolidBlocksTheGreeting()
        {
            var origin = new Vector3(0, 200, 0);
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var station = desk.AddComponent<Station>();
                station.kind = StationKind.Shop;
                desk.transform.position = origin + Vector3.forward * 2;
                blocker.transform.position = origin + Vector3.forward * 6;
                Physics.SyncTransforms();
                bool Sees(float metres) => MerchantVisit.Visible(origin, origin + Vector3.forward * metres, station, "buyer");
                Assert.False(Sees(11.9f));
                blocker.transform.rotation = Quaternion.Euler(0, 45, 0);
                Physics.SyncTransforms();
                Assert.False(Sees(12));
                blocker.transform.position += Vector3.right * 3;
                Physics.SyncTransforms();
                Assert.True(Sees(11.9f));
                Assert.True(Sees(12));
                Assert.False(Sees(12.1f));
            }
            finally
            {
                Object.DestroyImmediate(desk);
                Object.DestroyImmediate(blocker);
            }
        }
    }
}
