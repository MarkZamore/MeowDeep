using System;
using UnityEngine;

namespace MeowDeep
{
    // The altar ritual of the fifth floor. Once the five artifacts sit in the altar, the altar wakes and waits for
    // the start word. Then it shows one of ten words at a time in a random order; three words named in a row bring the
    // last artifact onto the central pedestal. A wrong or stumbled word starts the row again with a new word, as many
    // times as it takes. Every player can answer, by voice or in the text chat; the host judges.
    // The speech test room has a practice altar: always awake, with no artifact to bring, and ready to begin again.
    public static class RitualRules
    {
        public const int Idle = 0, Chanting = 1, Done = 2;
        public const int WordCount = 10, Needed = 3;
        // A word heard or typed so badly that it matches no word of the ritual.
        public const int Stumble = -1;
        // A cat speaks or writes to the altar from anywhere in its hall.
        public const float Reach = 9f, ReachHeight = 3f;

        public enum Answer { Ignored, Began, Correct, Missed, Completed }

        // All five artifacts sit in the altar, or this is the practice altar of the speech test room.
        public static bool Awake(WorldState world) =>
            world != null && (Practice(world) || world.floor == 5 && world.sockets == 31 && world.fusedParts == 31);

        public static bool Practice(WorldState world) => world != null && world.phase == VoiceRoom.Phase;

        public static bool Hears(Vector3 speaker, Vector3 altar)
        {
            var offset = speaker - altar;
            return new Vector2(offset.x, offset.z).magnitude <= Reach && Mathf.Abs(offset.y) <= ReachHeight;
        }

        // The start word: the altar shows its first word. Said during the ritual it is just another wrong word.
        // The practice altar begins again after it is done.
        public static Answer Begin(WorldState world, Func<int, int> roll)
        {
            if (world != null && world.ritual == Chanting) return Hear(world, Stumble, roll);
            if (!Awake(world) || world.ritual == Done && !Practice(world)) return Answer.Ignored;
            world.ritual = Chanting;
            world.ritualCount = world.ritualShown = 0;
            Show(world, roll, -1);
            world.ritualPulse++;
            return Answer.Began;
        }

        // A word of the ritual by index, or Stumble.
        public static Answer Hear(WorldState world, int word, Func<int, int> roll)
        {
            if (!Awake(world) || world.ritual != Chanting || word < Stumble || word >= WordCount) return Answer.Ignored;
            world.ritualPulse++;
            if (word == world.ritualWord)
            {
                if (++world.ritualCount >= Needed)
                {
                    Complete(world);
                    return Answer.Completed;
                }
                Show(world, roll, world.ritualWord);
                return Answer.Correct;
            }
            world.ritualMisses++;
            world.ritualCount = 0;
            world.ritualShown = 0;
            Show(world, roll, world.ritualWord);
            return Answer.Missed;
        }

        // The last artifact appears on the central pedestal. Also the console's "artifact unlock" on the fifth floor.
        public static bool Complete(WorldState world)
        {
            if (!Awake(world) || world.ritual == Done) return false;
            world.ritual = Done;
            world.ritualCount = Needed;
            var key = world.items == null ? null : Array.Find(world.items, item => item != null && item.id == 6);
            if (key != null) key.active = true;
            return true;
        }

        public static void Reset(WorldState world)
        {
            world.ritual = world.ritualWord = world.ritualCount = world.ritualShown = 0;
            world.ritualPulse = world.ritualMisses = 0;
        }

        // A random word not shown since the row began and other than the one just shown.
        static void Show(WorldState world, Func<int, int> roll, int avoid)
        {
            int free = 0;
            for (int i = 0; i < WordCount; i++)
                if (Open(world, i, avoid)) free++;
            if (free == 0)
            {
                world.ritualShown = 0;
                for (int i = 0; i < WordCount; i++)
                    if (i != avoid) free++;
            }
            int pick = Mathf.Clamp(roll != null ? roll(free) : 0, 0, free - 1);
            for (int i = 0; i < WordCount; i++)
            {
                if (!Open(world, i, avoid) || pick-- > 0) continue;
                world.ritualWord = i;
                world.ritualShown |= 1 << i;
                return;
            }
        }

        static bool Open(WorldState world, int word, int avoid) => word != avoid && (world.ritualShown & (1 << word)) == 0;

        internal static bool Valid(WorldState world) =>
            world.ritual is >= Idle and <= Done && world.ritualWord is >= 0 and < WordCount &&
            world.ritualCount is >= 0 and <= Needed && (world.ritualShown & ~((1 << WordCount) - 1)) == 0 &&
            world.ritualPulse >= 0 && world.ritualMisses >= 0 && (world.ritual == Idle || world.floor == 5 || Practice(world));
    }
}
