using UnityEngine;

namespace MeowDeep
{
    // Pure rules of the room puzzles: pressure plates, levers and the doors they open.
    public static class MechanismRules
    {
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

        // Smooth start and stop of the door leaf as it sinks.
        public static float Ease(float progress) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
    }
}
