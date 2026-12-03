using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace MeowDeep.Tests
{
    public sealed class LanSuccessionTests
    {
        // Real ephemeral UDP sockets probe the future server endpoint. The reliable control path
        // and monotonic clock are local so a partition can be reproduced without stopping a Player.
        sealed class Group : IDisposable
        {
            public readonly LanSuccession host;
            public readonly LanSuccession[] guests;
            public readonly bool[] linked;
            public double now = 1;

            public Group(int count)
            {
                guests = new LanSuccession[count];
                linked = Enumerable.Repeat(true, count).ToArray();
                host = new LanSuccession(true, "host", "127.0.0.1",
                    (peer, packet) => { if (linked[peer]) guests[peer].ReceiveLease(packet); },
                    _ => { }, peer => "guest" + peer, () => now);
                for (int i = 0; i < count; i++)
                {
                    int peer = i;
                    guests[i] = new LanSuccession(false, "guest" + peer, "127.0.0.1", (_, _) => { },
                        packet => { if (linked[peer]) host.FromPeer(peer, "127.0.0.1", packet); },
                        _ => null, () => now);
                    guests[i].Announce();
                }
                Run(2);
                Assert.That(host.HasPlan && guests.All(g => g.HasPlan), Is.True);
                Assert.That(host.Candidate, Is.EqualTo("guest0"));
            }

            public void Run(double seconds)
            {
                int[] peers = Enumerable.Range(0, guests.Length).Where(i => linked[i]).ToArray();
                for (double end = now + seconds; now < end; now += .04)
                {
                    host.Tick(peers);
                    for (int i = 0; i < guests.Length; i++) if (linked[i]) guests[i].Tick(Array.Empty<int>());
                    Thread.Sleep(1);
                }
            }

            public void Dispose()
            {
                foreach (var guest in guests) guest.Dispose();
                host.Dispose();
            }
        }

        [Test]
        public void PartitionOfTwoFencesOriginalHostBeforeStandbyAdvances()
        {
            using var group = new Group(1);
            group.linked[0] = false;
            group.now += LanSuccession.HostLease + .1;
            Assert.That(group.host.HasLease, Is.False);
            Assert.That(group.guests[0].CanPromote, Is.False);
            group.now += LanSuccession.StandbyWait;
            Assert.That(group.guests[0].CanPromote, Is.True);
        }

        [Test]
        public void LostStandbyCannotResumeAfterWitnessFencesIt()
        {
            using var group = new Group(2);
            group.linked[0] = false;
            group.host.PeerLeft(0);
            group.Run(12);
            Assert.That(group.host.HasLease, Is.True);
            Assert.That(group.host.Candidate, Is.EqualTo("guest1"));
            Assert.That(group.guests[0].CanPromote, Is.False);
        }

        [Test]
        public void LostPrimaryNeedsBothStandbyAndWitness()
        {
            using var group = new Group(2);
            group.now += LanSuccession.StandbyWait + 1;
            Assert.That(group.host.HasLease || group.guests[0].CanPromote, Is.False);
            for (int i = 0; i < 20 && !group.guests[0].CanPromote; i++)
            {
                group.guests[1].TickOffline();
                group.guests[0].TickOffline();
                group.now += .12;
                Thread.Sleep(1);
            }
            Assert.That(group.guests[0].CanPromote, Is.True);
            Assert.That(group.guests[1].CanPromote, Is.False);
        }
    }
}
