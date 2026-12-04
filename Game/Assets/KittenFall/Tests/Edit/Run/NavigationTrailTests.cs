
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MeowDeep.Tests
{
    public sealed class NavigationTrailTests
    {
        [Test]
        public void OldThrowBindingDoesNotBecomeNavigation()
        {
            var old = CrewControls.Repair(null);
            old[11] = "T";
            old[13] = "G";
            var upgraded = CrewControls.Repair(CrewControls.Upgrade(old, 2));
            Assert.That(upgraded.Take(13), Is.EqualTo(old.Take(13)));
            Assert.That(upgraded[13], Is.Not.EqualTo("G").And.Not.EqualTo("T"));
            Assert.That(CrewControls.Repair(null)[13], Is.EqualTo("T"));
        }

        [Test]
        public void TrailOvertakesTheCatAndRetiresOldPrintsThroughTheEnd()
        {
            var early = NavigationTrail.Window(40f, .5f);
            var middle = NavigationTrail.Window(40f, 4f);
            var end = NavigationTrail.Window(40f, 40f / NavigationTrail.Speed + .5f);
            var gone = NavigationTrail.Window(40f, 10f);
            Assert.That(NavigationTrail.Speed, Is.GreaterThan(ActorTuning.SprintSpeed));
            Assert.That(early.tail, Is.Zero);
            Assert.That(middle.tail, Is.GreaterThan(0));
            Assert.That(middle.head - middle.tail, Is.EqualTo(12f).Within(.001f));
            Assert.That(end, Is.EqualTo((28f, 40f)));
            Assert.That(gone.tail, Is.GreaterThan(gone.head));
            Assert.That(NavigationTrail.Recharge(5f), Is.Zero);
            Assert.That(NavigationTrail.Recharge(2.5f), Is.EqualTo(.5f));
            Assert.That(NavigationTrail.Recharge(0f), Is.EqualTo(1f));
        }

        [Test]
        public void EveryThoughtSetHasThreeUniqueLinesAndAvoidsAnImmediateRepeat()
        {
            var sets = new HashSet<string[]>();
            void Add(TrailTarget target, int index = 0, int variant = 0) =>
                sets.Add(TrailThoughts.For(new TrailGoal(target, index, Vector3.zero, thought: variant)));
            foreach (var target in new[] { TrailTarget.Puzzle, TrailTarget.Relic, TrailTarget.Exit, TrailTarget.HandIn })
            {
                int last = target == TrailTarget.Puzzle ? 4 : target == TrailTarget.Relic ? 6 : 5;
                for (int index = 1; index <= last; index++)
                    Add(target, target == TrailTarget.HandIn && index == 5 ? 6 : index);
            }
            Add(TrailTarget.Chest);
            Add(TrailTarget.Chest, variant: 1);
            Add(TrailTarget.DroppedKey);
            Add(TrailTarget.Gate);
            Add(TrailTarget.Gate, variant: 1);
            Add(TrailTarget.Socket);
            Add(TrailTarget.BridgeBank);
            Add(TrailTarget.Climb);
            Add(TrailTarget.Plank);
            Add(TrailTarget.Ritual);
            Add(TrailTarget.Ritual, variant: 1);
            Assert.That(sets.All(set => set.Length == 3));
            Assert.That(sets.SelectMany(set => set).Distinct().Count(), Is.EqualTo(sets.Count * 3));
            for (int previous = 0; previous < 3; previous++)
                for (int roll = 0; roll < 2; roll++)
                    Assert.That(TrailThoughts.Pick(previous, _ => roll), Is.Not.EqualTo(previous));
        }
    }
}
