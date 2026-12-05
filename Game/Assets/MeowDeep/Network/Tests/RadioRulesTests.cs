using System;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public class RadioRulesTests
    {
        [TestCase("prerelease-10", "prerelease-10")]
        [TestCase("prerelease-11", "prerelease-11")]
        [TestCase("prerelease-01", "build-buildId")]
        [TestCase("prerelease-0", "build-buildId")]
        [TestCase("0.1.0", "build-buildId")]
        public void CompatibilityUsesTheReleaseTagOrTheBuildId(string version, string expected)
        {
            Assert.AreEqual(expected, RadioLink.CompatibilityVersion(version, "buildId", false));
            Assert.AreEqual("editor-" + version, RadioLink.CompatibilityVersion(version, "buildId", true));
        }

        [Test]
        public void PackedSnapshotRoundTripsFullCrewRelicsAndFinalEncounter()
        {
            var entropy = new System.Random(109);
            float Sample() => (float)(entropy.NextDouble() * 4 - 2);
            Vector3 Vector() => new Vector3(Sample(), Sample(), Sample());
            var state=new WorldState { floor=5, phase="Dungeon", scene="Floor5",
                sceneEpoch=777, snapshot=4096, crew=new CrewMember[6], items=new Relic[6] };
            for (int i=0;i<6;i++)
            {
                var id=new string((char)('a'+i),120)+i;
                state.crew[i]=new CrewMember { id=id, index=i, name=new string((char)('Я'-i),32),
                    hp=41+i, grounded=true, emoteTime=1.234567f, stamina=.5234852f, held=i+1,
                    yaw=167.5678f, pitch=-76.9876f, lastInput=int.MaxValue-i, dev=true,
                    position=new Vector3(23.1345f+i,62.23456f,-45.5678f*i), velocity=new Vector3(-1.255455f,0,1.83737f) };
                state.crew[i].quickSlots = new[] { "Предмет 1", "Предмет 2", "Предмет 3" };
                state.crew[i].coins = 27 + i;
                state.crew[i].reaction = CrewReaction.Ragdoll;
                state.crew[i].reactionTime = .43f;
                state.crew[i].reactionDirection = Vector3.forward;
                state.crew[i].ragdollPose = new RagdollJointPose[32];
                for (int j = 0; j < state.crew[i].ragdollPose.Length; j++)
                    state.crew[i].ragdollPose[j] = new RagdollJointPose
                    {
                        position = state.crew[i].position + Vector(),
                        rotation = Quaternion.Euler(Vector() * 90),
                        linearVelocity = Vector(),
                        angularVelocity = Vector()
                    };
                state.items[i]=new Relic { id=i+1, owner=id, active=true, position=state.crew[i].position };
            }
            state.slot = 1;
            state.entry = RunCheckpoint.AtEntry(5, 1, 15, state.crew);
            state.runId = state.entry.runId;
            state.finalArtifactTaken = true;
            state.mimicChestIndex = -1;   // The mimic lives on the fourth floor.
            state.openedChests = 3;
            state.keyChests = 3;
            state.gateOpen = true;
            state.incubatorActive = state.entry.incubatorActive = true;
            state.incubatorPoint = Vector();
            state.incubatorYaw = 165f;
            state.openDoors = 5;
            state.reversedDoors = 4;
            state.brokenDoors = 2;
            state.doorAngles = new float[FloorDoor.MaxDoors];
            for (int i = 0; i < state.doorAngles.Length; i++) state.doorAngles[i] = Mathf.Round(Sample() * 500f) / 1000f;
            state.doorDebris = new[] { new DoorDebris { index = 1, position = Vector(), rotation = Quaternion.Euler(Vector() * 90) } };
            // The Barracks keep one enemy, the king with his three rats.
            var kinds = new[] { EnemyKind.RatKing };
            state.watchers = new WatcherState[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                var watcher = new WatcherState
                {
                    id = i + 1, kind = kinds[i], position = Vector(), yaw = Sample() * 90,
                    deployed = true, mode = "Chase", victim = state.crew[i].id, clue = Vector(),
                    corners = new Vector3[24], noticed = Array.ConvertAll(state.crew, member => member.id),
                    attention = new float[state.crew.Length]
                };
                for (int j = 0; j < watcher.corners.Length; ++j) watcher.corners[j] = Vector();
                if (kinds[i] == EnemyKind.RatKing)
                {
                    watcher.ratPositions = new[] { Vector(), Vector(), Vector() };
                    watcher.markedPlayer = state.crew[i].id;
                    watcher.moveAnimation = 2f;
                    watcher.gaitPhase = .73f;
                    watcher.ratReportPoint = Vector();
                    watcher.ratReportPending = true;
                    watcher.ratScouts = new[]
                    {
                        new RatScoutState { witness = state.crew[1].id, contact = state.crew[1].id, sighting = Vector(), speed = 2f },
                        new RatScoutState { stunned = 1.8f, yaw = 32f },
                        new RatScoutState { patrol = 14, speed = 1f, gaitPhase = .42f }
                    };
                }
                state.watchers[i] = watcher;
            }
            state.watcher = state.watchers[0];
            var packet=RadioLink.Snapshot(state);
            Assert.IsNull(packet.text);
            Assert.Less(packet.data.Length,RadioLink.MaxPackedWorld);
            var copy=RadioLink.UnpackWorld(packet.data);
            Assert.AreEqual(JsonUtility.ToJson(state),JsonUtility.ToJson(copy));
            Assert.True(RadioLink.ValidSnapshot(copy, state.crew[0].id));
            TestContext.WriteLine("6 crew / 6 relics / the king + 3 rats, packed bytes: "+packet.data.Length);
        }
        [TestCase(false,false,true)]
        [TestCase(false,true,true)]
        [TestCase(true,true,true)]
        [TestCase(true,false,false)]
        public void HostSelectsChatRecipients(bool fromDead,bool toDead,bool visible)
            => Assert.AreEqual(visible,RadioLink.ChatAudience(fromDead,toDead));

        [Test]
        public void SnapshotValidationPreservesTheCurrentWorldOnCorruptData()
        {
            var actor = new CrewMember { id = "guest", index = 2 };
            var state = new WorldState { scene = "Lobby", phase = "Lobby", sceneEpoch = 4, crew = new[] { actor } };
            Assert.IsTrue(RadioLink.ValidSnapshot(state, actor.id));
            state.crew = new CrewMember[] { actor, null };
            Assert.IsFalse(RadioLink.ValidSnapshot(state, actor.id));
            state.crew = new[] { actor, new CrewMember { id = "other", index = 2 } };
            Assert.IsFalse(RadioLink.ValidSnapshot(state, actor.id));
            state.crew = new[] { actor };
            state.items = new[] { new Relic { id = 1, active = true, owner = actor.id } };
            Assert.IsFalse(RadioLink.ValidSnapshot(state, actor.id));
            actor.held = 1;
            Assert.IsTrue(RadioLink.ValidSnapshot(state, actor.id));
            state.items[0].owner = "unknown";
            Assert.IsFalse(RadioLink.ValidSnapshot(state, actor.id));
            state.items = new Relic[] { null };
            Assert.IsFalse(RadioLink.ValidSnapshot(state, actor.id));
            Assert.IsNull(RadioLink.UnpackWorld(new byte[] { 0xff, 0xff, 0xff, 0xff }));
        }

        [Test]
        public void CommandsMatchBothHostAndSceneGeneration()
        {
            var state = new WorldState { sceneEpoch = 7, hostEpoch = 2 };
            var packet = new RadioPacket(RadioOp.Input, "{}") { hostEpoch = 2, sceneEpoch = 7 };
            Assert.IsTrue(RadioLink.Current(packet, state));
            packet.hostEpoch--;
            Assert.IsFalse(RadioLink.Current(packet, state));
            packet.hostEpoch++;
            packet.sceneEpoch--;
            Assert.IsFalse(RadioLink.Current(packet, state));
        }

        [Test]
        public void RejoiningPlayerProvesOwnershipAndPasswordForThisChallenge()
        {
            var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MeowDeep-" + Guid.NewGuid().ToString("N"));
            string file = System.IO.Path.Combine(directory, "profile.key");
            try
            {
                var challenge = new JoinChallenge { protocol = "test", nonce = NetworkIdentity.RandomToken(),
                    salt = NetworkIdentity.RandomToken(), locked = true };
                var key = NetworkIdentity.RoomKey("kitten", challenge.salt);
                string firstId;
                using (var player = NetworkIdentity.Load(directory, "profile"))
                {
                    firstId = player.Id;
                    var correct = player.Answer(challenge, "Кот", "kitten");
                    Assert.IsTrue(NetworkIdentity.Verify(challenge, correct, key));
                    var voice = NetworkIdentity.RandomToken();
                    string welcome = player.SignWelcome(correct, "room", true, voice);
                    Assert.IsTrue(NetworkIdentity.VerifyHost(player.Id, player.modulus, welcome, firstId,
                        correct.clientNonce, "room", true, voice));
                    Assert.IsFalse(NetworkIdentity.VerifyHost(player.Id, player.modulus, welcome, firstId,
                        NetworkIdentity.RandomToken(), "room", true, voice));
                    var wrong = player.Answer(challenge, "Кот", "другой");
                    Assert.IsFalse(NetworkIdentity.Verify(challenge, wrong, key));
                    correct.id = Guid.NewGuid().ToString("D");
                    Assert.IsFalse(NetworkIdentity.Verify(challenge, correct, key));
                    correct.id = firstId;
                    challenge.nonce = NetworkIdentity.RandomToken();
                    Assert.IsFalse(NetworkIdentity.Verify(challenge, correct, key));
                }
                using var reopened = NetworkIdentity.Load(directory, "profile");
                Assert.AreEqual(firstId, reopened.Id);
                Assert.IsTrue(NetworkIdentity.Verify(challenge, reopened.Answer(challenge, "Кот", "kitten"), key));
            }
            finally
            {
                if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
                if (System.IO.Directory.Exists(directory)) System.IO.Directory.Delete(directory);
            }
        }
    }
}
