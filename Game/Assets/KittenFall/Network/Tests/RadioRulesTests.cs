using System;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public class RadioRulesTests
    {
        [Test]
        public void PackedSnapshotRoundTripsAllCrewAndRelics()
        {
            var state=new WorldState { floor=5, phase="Dungeon", scene="Floor5",
                sceneEpoch=777, snapshot=4096, crew=new CrewMember[6], items=new Relic[6] };
            for (int i=0;i<6;i++)
            {
                var id=new string((char)('a'+i),120)+i;
                state.crew[i]=new CrewMember { id=id, index=i, name=new string((char)('Я'-i),32),
                    hp=41+i, grounded=true, emoteTime=1.234567f, stamina=.5234852f, held=i+1,
                    yaw=167.5678f, pitch=-76.9876f, lastInput=int.MaxValue-i, dev=true,
                    position=new Vector3(23.1345f+i,62.23456f,-45.5678f*i), velocity=new Vector3(-1.255455f,0,1.83737f) };
                state.crew[i].reaction = CrewReaction.Ragdoll;
                state.crew[i].reactionTime = .43f;
                state.crew[i].reactionDirection = Vector3.forward;
                state.crew[i].ragdollPose = new RagdollJointPose[11];
                for (int j = 0; j < 11; j++)
                    state.crew[i].ragdollPose[j] = new RagdollJointPose
                    {
                        position = state.crew[i].position + new Vector3(j * .23f, j * .41f, j * .17f),
                        rotation = Quaternion.Euler(i * 7f, j * 11f, (i + j) * 31f)
                    };
                state.items[i]=new Relic { id=i+1, owner=id, active=true, position=state.crew[i].position };
            }
            var packet=RadioLink.Snapshot(state);
            Assert.IsNull(packet.text);
            Assert.Less(packet.data.Length,RadioLink.MaxPackedWorld);
            var copy=RadioLink.UnpackWorld(packet.data);
            Assert.AreEqual(JsonUtility.ToJson(state),JsonUtility.ToJson(copy));
            TestContext.WriteLine("6 crew / 6 relics, packed bytes: "+packet.data.Length);
        }
        [TestCase(false,false,true)]
        [TestCase(false,true,true)]
        [TestCase(true,true,true)]
        [TestCase(true,false,false)]
        public void HostSelectsChatRecipients(bool fromDead,bool toDead,bool visible)
            => Assert.AreEqual(visible,RadioLink.ChatAudience(fromDead,toDead));

        [TestCase(-.65f)]
        [TestCase(0f)]
        [TestCase(.77f)]
        public void LanVoiceMuLawPreservesAmplitude(float sample)
            => Assert.AreEqual(sample,LanVoice.Decode(LanVoice.Encode(sample)),.025f);
    }
}
