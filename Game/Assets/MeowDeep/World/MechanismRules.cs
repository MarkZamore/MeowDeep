using UnityEngine;

namespace MeowDeep
{
    // Compass points of a weather vane, clockwise from north as seen from above. North is the vane's +Z axis.
    public enum Compass { North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest }

    // Pure rules of the room puzzles: pressure plates, levers, weather vanes and the doors, bridges and
    // pedestals they drive.
    public static class MechanismRules
    {
        // What the parts of one group show right now. Decoy plates are counted apart from the real ones.
        public struct Tally
        {
            public int pressed, plates, decoys, on, levers, aimed, vanes;
        }

        // A plate is pressed while the load resting on it weighs at least its threshold.
        public static bool Pressed(float load, float minWeight) => load >= Mathf.Max(.01f, minWeight);

        // A lever switches only once its handle has passed the switch angle by the dead band, so a handle
        // resting near the middle does not flicker.
        public static bool LeverOn(float tilt, bool was, float switchAngle, float band)
        {
            band = Mathf.Abs(band);
            if (tilt > switchAngle + band) return true;
            if (tilt < switchAngle - band) return false;
            return was;
        }

        // needed < 0: every one of the group; 0: none are required; otherwise at least that many.
        public static bool Enough(int active, int total, int needed) => needed < 0 ? active >= total : active >= needed;

        // A door opens when both conditions of its group hold. A door that stays open ignores later changes.
        public static bool DoorOpen(int pressed, int plates, int platesNeeded, int on, int levers, int leversNeeded,
            bool wasOpen, bool stayOpen) =>
            stayOpen && wasOpen || Enough(pressed, plates, platesNeeded) && Enough(on, levers, leversNeeded);

        // The conditions of a group hold: enough plates, levers and vanes, and no decoy plate pressed.
        public static bool Met(in Tally group, int platesNeeded, int leversNeeded, int vanesNeeded) =>
            group.decoys == 0 && Enough(group.pressed, group.plates, platesNeeded) &&
            Enough(group.on, group.levers, leversNeeded) && Enough(group.aimed, group.vanes, vanesNeeded);

        // A pedestal opens once its puzzle is solved and stays open for the rest of the floor.
        public static bool Latched(bool solved, bool wasOpen) => wasOpen || solved;

        // A bridge starts to turn only from rest and only while nothing stands on it. Once started, it finishes.
        public static bool BridgeTurned(bool wanted, bool turned, bool settled, bool occupied) =>
            wanted != turned && settled && !occupied ? wanted : turned;

        // The next compass point clockwise: a quarter turn, or an eighth with diagonals.
        public static Compass NextHeading(Compass heading, bool diagonals)
        {
            var snapped = Snap(heading, diagonals);
            return (Compass)(((int)snapped + (diagonals ? 1 : 2)) % 8);
        }

        // A vane of four directions has no diagonal points: an odd heading rounds back to the main point.
        public static Compass Snap(Compass heading, bool diagonals)
        {
            int point = ((int)heading % 8 + 8) % 8;
            return (Compass)(diagonals ? point : point & ~1);
        }

        // Clockwise angle from north as seen from above, the same as a turn around Unity's Y axis.
        public static float Bearing(Compass heading) => (int)heading * 45f;

        // Smooth start and stop of the door leaf as it sinks.
        public static float Ease(float progress) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
    }
}
