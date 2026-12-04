#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace MeowDeep.Tests
{
    public sealed class AltarRitualPlayTests
    {
        [UnityTest]
        public IEnumerator FiveArtifactsWakeTheAltarAndThreeWordsInARowBringTheLastOne()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            yield return SceneManager.LoadSceneAsync("Floor5");
            yield return null;
            var map = WorldMap.Current;
            var state = game.State;
            var actor = state.Find(game.LocalId);
            Assert.NotNull(actor);
            var altar = Object.FindAnyObjectByType<AltarRitual>();
            Assert.NotNull(altar, "The fifth floor has its altar ritual.");
            Assert.That(Vector3.Distance(map.key, altar.ArtifactSpot), Is.LessThan(.01f), "The last artifact appears over the central pedestal.");
            Assert.That(Vector3.Distance(Expedition.Home(map, 6), altar.ArtifactSpot), Is.LessThan(.01f));

            // The wall hints stand flat on the walls of the hall, facing the altar, and wait for the altar to wake.
            Assert.That(altar.Hints.Count, Is.InRange(2, 4));
            foreach (var hint in altar.Hints)
            {
                Assert.False(hint.gameObject.activeSelf);
                var into = hint.forward;
                Assert.True(Physics.Raycast(hint.position - into * .2f, into, out var wall, .4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), $"No wall behind the hint at {hint.position}");
                Assert.That(Vector3.Dot(wall.normal, -into), Is.GreaterThan(.95f));
                float apart = new Vector2(hint.position.x - altar.transform.position.x, hint.position.z - altar.transform.position.z).magnitude;
                Assert.That(apart, Is.InRange(3f, 10f));
            }
            var column = altar.transform.Find("Light column").gameObject;
            Assert.False(column.activeSelf);

            void Use(Station target)
            {
                var bounds = target.GetComponentInChildren<Collider>().bounds;
                for (int ring = 0; ring < 3; ring++)
                    for (int i = 0; i < 24; i++)
                    {
                        var radial = Quaternion.Euler(0, i * 15, 0) * Vector3.forward;
                        var foot = new Vector3(bounds.center.x, map.spawns[0].y + .2f, bounds.center.z) + radial * (1.1f + .4f * ring);
                        if (!NavMesh.SamplePosition(foot, out var ground, .5f, NavMesh.AllAreas)) continue;
                        actor.position = ground.position;
                        var look = Quaternion.LookRotation(bounds.center - CrewMotion.Eyes(actor)).eulerAngles;
                        actor.yaw = look.y;
                        actor.pitch = Mathf.DeltaAngle(0, look.x);
                        if (CrewMotion.Aim(actor) != target) continue;
                        game.Interact(actor.id);
                        return;
                    }
                Assert.Fail("No interaction ray reached " + target.name + " at " + bounds.center);
            }

            Assert.AreEqual(VoiceCommand.None, VoiceEar.Simulate(VoiceLexicon.RitualCaption(-1, GameSettings.Language)),
                "Until the altar wakes its words are plain talk.");
            var stations = map.GetComponentsInChildren<Station>();
            var display = map.GetComponent<WorldDisplay>();
            for (int piece = 1; piece <= 5; piece++)
            {
                var relic = state.items.Single(item => item.id == piece);
                Assert.True(relic.active, $"Artifact {piece} waits on the floor.");
                if (piece < 5)
                    Assert.That(new Vector2(relic.position.x - altar.transform.position.x, relic.position.z - altar.transform.position.z).magnitude,
                        Is.LessThan(6f), $"Artifact {piece} from the upper floors waits in the altar hall.");
                Assert.True(RelicRules.Take(actor, relic));
                Use(stations.First(s => s.kind == StationKind.Socket && (state.sockets & (1 << s.index)) == 0));
                Assert.Zero(actor.held, $"Artifact {piece} sits in the altar.");
                if (piece < 5) Assert.False(RitualRules.Awake(state));
            }
            Assert.True(RitualRules.Awake(state));
            Assert.False(state.items.Single(item => item.id == 6).active, "The last socket alone does not bring the last artifact.");

            // The seated artifacts rise and turn, the beams light and the hints appear.
            yield return null;
            var rest = Enumerable.Range(0, 5).Select(i => display.items[i].transform.position.y).ToArray();
            var turn = display.items[0].transform.rotation;
            yield return new WaitForSeconds(3f);
            for (int i = 0; i < 5; i++)
                Assert.That(display.items[i].transform.position.y - rest[i], Is.GreaterThan(.2f), $"Artifact {i + 1} floats");
            Assert.That(Quaternion.Angle(turn, display.items[0].transform.rotation), Is.GreaterThan(5f), "The artifact turns");
            Assert.True(column.activeSelf, "Light rises from the altar.");
            Assert.True(altar.Hints.All(hint => hint.gameObject.activeSelf), "The walls show how to begin.");

            // From the hall: a cat on the floor a few metres from the altar.
            Assert.True(NavMesh.SamplePosition(altar.transform.position + Vector3.right * 3.5f - Vector3.up * altar.floorBelow,
                out var hall, 2f, NavMesh.AllAreas));
            actor.position = hall.position;
            int pulse = state.ritualPulse;
            game.HearChat(actor.id, "ребята, давайте начнём");
            Assert.AreEqual(pulse, state.ritualPulse, "Talk in the chat is not a word of the ritual.");
            game.HearChat(actor.id, "Старт");
            Assert.AreEqual(RitualRules.Chanting, state.ritual, "The start word in the chat begins the ritual.");
            yield return new WaitForSeconds(.8f);
            Assert.False(altar.Hints.Any(hint => hint.gameObject.activeSelf), "The hints leave once the ritual begins.");
            var word = altar.transform.Find("Ritual word");
            var caption = word.GetComponentsInChildren<TextMesh>().Where(text => text.gameObject.activeInHierarchy).Select(text => text.text).ToArray();
            Assert.That(caption, Does.Contain(VoiceLexicon.RitualCaption(state.ritualWord, GameSettings.Language)),
                "The word to name hangs over the altar.");

            // Two right words, then a slip: the row starts again. The first goes the way of recognized speech.
            Assert.AreEqual(VoiceCommand.Word1 + state.ritualWord,
                VoiceEar.Simulate(VoiceLexicon.RitualCaption(state.ritualWord, GameSettings.Language)));
            float heard = Time.realtimeSinceStartup + 2f;
            while (state.ritualCount == 0 && Time.realtimeSinceStartup < heard) yield return null;
            Assert.AreEqual(1, state.ritualCount, "The host hears the spoken word through the cat's input.");
            game.HearChat(actor.id, VoiceLexicon.RitualCaption(state.ritualWord, "en"));
            Assert.AreEqual(2, state.ritualCount, "Voice and chat in any language count.");
            game.HearRitual(actor, VoiceCommand.Word1 + (state.ritualWord + 1) % RitualRules.WordCount);
            Assert.AreEqual(0, state.ritualCount, "A wrong word starts the row again.");
            Assert.AreEqual(1, state.ritualMisses);
            game.HearRitual(actor, VoiceCommand.Word1 + state.ritualWord);
            game.HearChat(actor.id, "сплетенние!!");
            Assert.AreEqual(0, state.ritualCount, "A typo is a stumble.");

            // A cat out of the hall is not heard.
            var far = actor.position;
            actor.position = map.spawns[0];
            game.HearRitual(actor, VoiceCommand.Word1 + state.ritualWord);
            Assert.AreEqual(0, state.ritualCount);
            actor.position = far;

            // Any other word said aloud is a wrong word too: it turns red, and a new word follows once it has gone.
            game.HearRitual(actor, VoiceCommand.Word1 + state.ritualWord);
            Assert.AreEqual(1, state.ritualCount);
            string missed = VoiceLexicon.RitualCaption(state.ritualWord, GameSettings.Language);
            int misses = state.ritualMisses;
            Assert.AreEqual(VoiceCommand.Stumble, VoiceEar.Simulate("кошка"));
            yield return Until(() => state.ritualMisses > misses);
            Assert.AreEqual(0, state.ritualCount, "An unrelated word starts the row again.");
            yield return null;
            var red = word.GetComponentsInChildren<TextMesh>().Where(text => text.gameObject.activeInHierarchy).ToArray();
            Assert.AreEqual(1, red.Length, "The next word waits for the wrong one to go.");
            Assert.AreEqual(missed, red[0].text);
            Assert.That(red[0].color.r, Is.GreaterThan(.8f));
            Assert.That(red[0].color.g, Is.LessThan(.5f), "The wrong word is red.");
            yield return new WaitForSeconds(1.2f);
            caption = word.GetComponentsInChildren<TextMesh>().Where(text => text.gameObject.activeInHierarchy).Select(text => text.text).ToArray();
            Assert.That(caption, Is.EqualTo(new[] { VoiceLexicon.RitualCaption(state.ritualWord, GameSettings.Language) }));
            Assert.AreNotEqual(missed, caption[0]);
            // A word the model does not know reaches the game as no words at all; it is wrong as well.
            misses = state.ritualMisses;
            Assert.AreEqual(VoiceCommand.Stumble, VoiceEar.Simulate(VoiceLexicon.Unknown));
            yield return Until(() => state.ritualMisses > misses);
            // In the chat any other single word is wrong; a longer line is talk.
            misses = state.ritualMisses;
            game.HearChat(actor.id, "привет");
            Assert.AreEqual(misses + 1, state.ritualMisses);
            game.HearChat(actor.id, "ребята, какое слово?");
            Assert.AreEqual(misses + 1, state.ritualMisses);

            for (int i = 0; i < RitualRules.Needed; i++)
            {
                Assert.False(state.items.Single(item => item.id == 6).active);
                game.HearRitual(actor, VoiceCommand.Word1 + state.ritualWord);
            }
            Assert.AreEqual(RitualRules.Done, state.ritual);
            var last = state.items.Single(item => item.id == 6);
            Assert.True(last.active, "Three words in a row bring the last artifact.");
            Assert.That(Vector3.Distance(last.position, altar.ArtifactSpot), Is.LessThan(.01f));
            yield return null;
            Assert.True(display.items[5].activeSelf);
            Assert.That(Vector3.Distance(display.items[5].transform.position, altar.ArtifactSpot), Is.LessThan(.05f));
            // The five artifacts leave their sockets for the last one: they fly into the central pedestal and are gone.
            Assert.That(Enumerable.Range(0, 5).Count(i => display.items[i].activeSelf), Is.EqualTo(5), "They are still on their way.");
            yield return new WaitForSeconds(1.5f);
            for (int i = 0; i < 5; i++) Assert.False(display.items[i].activeSelf, $"Artifact {i + 1} merged into the last one.");
            Assert.True(column.activeSelf, "The altar shines while the last artifact rests on it.");
            var keyStation = display.items[5].GetComponentInChildren<Station>();
            Assert.AreEqual(StationKind.Key, keyStation.kind);
            Use(keyStation);
            Assert.AreEqual(6, actor.held, "A cat takes the last artifact from the central pedestal.");
            Assert.False(state.exitOpen);
            yield return new WaitForSeconds(2f);
            Assert.False(column.activeSelf, "The light goes out once the last artifact is taken.");
            Assert.False(altar.GetComponentInChildren<Light>(true).enabled);
            Assert.False(word.gameObject.activeSelf);
        }

        // The speech test room carries the same altar for practice: awake from the start, with its own five artifacts,
        // and ready to begin again after the ritual.
        [UnityTest]
        public IEnumerator TheSpeechRoomHasAPracticeAltarThatBeginsAgain()
        {
            while (!Expedition.I) yield return null;
            var game = Expedition.I;
            game.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
            game.EnterVoiceRoom();
            float limit = Time.realtimeSinceStartup + 20;
            while ((SceneManager.GetActiveScene().name != VoiceRoom.Scene || game.State.transitioning) && Time.realtimeSinceStartup < limit)
                yield return null;
            Assert.AreEqual(VoiceRoom.Scene, SceneManager.GetActiveScene().name);
            var state = game.State;
            var map = WorldMap.Current;
            var altar = Object.FindAnyObjectByType<AltarRitual>();
            Assert.NotNull(altar, "The speech room has the altar of the fifth floor.");
            Assert.True(RitualRules.Practice(state));
            Assert.True(RitualRules.Awake(state));
            Assert.That(Vector3.Distance(Expedition.Home(map, 6), altar.ArtifactSpot), Is.LessThan(.01f));
            Assert.AreEqual(5, altar.seats.Length);
            Assert.True(altar.seats.All(seat => seat && seat.GetComponentInChildren<Renderer>()), "Five artifacts sit in its sockets.");
            Assert.False(altar.seats.Any(seat => seat.GetComponentInChildren<Collider>() || seat.GetComponentInChildren<Station>()),
                "They are only for show.");
            // The cats start in the hall, out of the altar's hearing.
            foreach (var spawn in map.spawns) Assert.False(RitualRules.Hears(spawn, altar.ArtifactSpot), $"Spawn {spawn}");
            yield return new WaitForSeconds(3f);
            Assert.That(altar.Hints.Count, Is.InRange(2, 4));
            Assert.True(altar.Hints.All(hint => hint.gameObject.activeSelf), "The walls show how to begin.");
            var column = altar.transform.Find("Light column").gameObject;
            Assert.True(column.activeSelf);
            string start = VoiceLexicon.RitualCaption(-1, GameSettings.Language);
            Assert.AreEqual(VoiceCommand.None, VoiceEar.Simulate(start), "In the hall the start word is talk.");

            var actor = state.Find(game.LocalId);
            Assert.True(NavMesh.SamplePosition(altar.transform.position + Vector3.right * 3.5f - Vector3.up * altar.floorBelow,
                out var near, 2f, NavMesh.AllAreas));
            actor.position = near.position;
            yield return new WaitForSeconds(.2f);
            Assert.AreEqual(VoiceCommand.Begin, VoiceEar.Simulate(start));
            yield return Until(() => state.ritual == RitualRules.Chanting);
            Assert.AreEqual(VoiceCommand.Stumble, VoiceEar.Simulate("кошка"));
            yield return Until(() => state.ritualMisses == 1);
            for (int i = 0; i < RitualRules.Needed; i++)
            {
                int pulse = state.ritualPulse;
                Assert.AreEqual(VoiceCommand.Word1 + state.ritualWord,
                    VoiceEar.Simulate(VoiceLexicon.RitualCaption(state.ritualWord, GameSettings.Language)));
                yield return Until(() => state.ritualPulse > pulse);
            }
            Assert.AreEqual(RitualRules.Done, state.ritual);
            yield return new WaitForSeconds(1.5f);
            Assert.False(altar.seats.Any(seat => seat.gameObject.activeSelf), "The artifacts merged into the last one.");
            Assert.True(column.activeSelf, "The practice altar keeps shining.");
            yield return new WaitForSeconds(2.2f);
            Assert.True(altar.seats.All(seat => seat.gameObject.activeSelf), "They come back for the next practice.");
            Assert.True(altar.Hints.All(hint => hint.gameObject.activeSelf));
            Assert.AreEqual(VoiceCommand.Begin, VoiceEar.Simulate(start));
            yield return Until(() => state.ritual == RitualRules.Chanting);
            Assert.AreEqual(0, state.ritualCount);
        }

        static IEnumerator Until(System.Func<bool> condition)
        {
            float limit = Time.realtimeSinceStartup + 3f;
            while (!condition() && Time.realtimeSinceStartup < limit) yield return null;
            Assert.True(condition(), "Timed out waiting for the host.");
        }

        [UnityTearDown]
        public IEnumerator ReturnToMenu()
        {
            if (Expedition.I) Expedition.I.Leave();
            yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "Menu");
        }
    }
}
#endif
