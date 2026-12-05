using System;

namespace MeowDeep
{
    // What the squad has done in the current run. The host counts it, the snapshot carries it to every cat and the
    // checkpoint of a floor keeps it, so a run continued from its slot goes on counting from that floor.
    [Serializable]
    public sealed class RunTally
    {
        public float seconds;
        public int chests, coins, stuns, falls;

        public RunTally Copy() => (RunTally)MemberwiseClone();

        internal bool Valid() => !float.IsNaN(seconds) && !float.IsInfinity(seconds) && seconds >= 0f &&
            chests >= 0 && coins >= 0 && stuns >= 0 && falls >= 0;
    }

    // The end of the last run: whether the squad won, how deep it went and its tally. Every new report has the next
    // number, so each cat opens the statistics window once for it.
    [Serializable]
    public sealed class RunReport
    {
        public int number, difficulty, floor;
        public bool won;
        public RunTally tally = new RunTally();

        internal bool Valid() => number >= 0 && floor >= 0 && floor <= 5 && difficulty >= 0 && tally?.Valid() == true;

        // "12:05" or "1:02:05".
        public static string Clock(float seconds)
        {
            int total = float.IsNaN(seconds) ? 0 : (int)Math.Max(0f, Math.Min(seconds, 359999f));
            int hours = total / 3600, minutes = total / 60 % 60, rest = total % 60;
            return hours > 0 ? $"{hours}:{minutes:00}:{rest:00}" : $"{minutes}:{rest:00}";
        }
    }
}
