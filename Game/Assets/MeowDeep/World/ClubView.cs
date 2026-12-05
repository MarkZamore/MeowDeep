using UnityEngine;

namespace MeowDeep
{
    // The stun club in the local cat's paws: its size, the grip below the lower right edge of the view and the swing.
    // At rest the club stands almost upright at the right of the view, the head about level with the crosshair.
    // A swing is a short wind-up over the shoulder, a fast diagonal blow towards the crosshair, a moment of
    // follow-through and an eased return. The club turns about its grip, not about its middle.
    public static class ClubView
    {
        // The club in first person is drawn this much larger than the other items in the paws.
        public const float Scale = 1.7f;
        // The handle in the visual's own axes: the club prefab is centred, the handle points down (-y).
        public static readonly Vector3 Grip = new Vector3(0f, -.135f, 0f);
        // Where the paw holds the grip, in view space, just below the frame, and how the club rests in it: upright,
        // the head leaning away from the eyes and a little outwards, so it never covers the crosshair.
        public static readonly Vector3 RestGrip = new Vector3(.43f, -.42f, .58f);
        public static readonly Vector3 RestTurn = new Vector3(35f, 0f, -13f);
        // The whole swing lasts this long, well inside the club's recovery.
        public const float Length = .56f;

        struct Key
        {
            public float time;
            public Vector3 shift, turn;
            public Key(float time, Vector3 shift, Vector3 turn) { this.time = time; this.shift = shift; this.turn = turn; }
        }

        static readonly Key[] Keys =
        {
            new Key(0f, Vector3.zero, Vector3.zero),
            // Wind-up: the paw pulls the head back over the right shoulder.
            new Key(.08f, new Vector3(.04f, .1f, -.03f), new Vector3(-40f, 0f, -15f)),
            // The blow: down and across through the crosshair, where ClubReach finds the enemy.
            new Key(.15f, new Vector3(-.12f, .08f, .14f), new Vector3(26f, -4f, 48f)),
            // Follow-through: the weight of the head carries it on to the lower left.
            new Key(.24f, new Vector3(-.2f, -.04f, .1f), new Vector3(62f, -10f, 82f)),
            new Key(Length, Vector3.zero, Vector3.zero),
        };

        public static bool Swinging(float elapsed) => elapsed >= 0f && elapsed < Length;

        // The offset of the grip in view space and the turn added to the rest pose, `elapsed` seconds into a swing.
        public static void Swing(float elapsed, out Vector3 shift, out Quaternion turn)
        {
            shift = Vector3.zero;
            turn = Quaternion.identity;
            if (!Swinging(elapsed)) return;
            for (int i = 1; i < Keys.Length; i++)
            {
                if (elapsed > Keys[i].time) continue;
                Key from = Keys[i - 1], to = Keys[i];
                float t = Mathf.InverseLerp(from.time, to.time, elapsed);
                // The wind-up and the return ease in and out; the blow accelerates into the hit.
                t = i == 2 ? t * t : i == Keys.Length - 1 ? Mathf.SmoothStep(0f, 1f, t) : 1f - (1f - t) * (1f - t);
                shift = Vector3.Lerp(from.shift, to.shift, t);
                turn = Quaternion.Slerp(Quaternion.Euler(from.turn), Quaternion.Euler(to.turn), t);
                return;
            }
        }

        // The pose of the club's origin in view space for a club of `scale` (its lossy scale).
        public static void Pose(float elapsed, Vector3 scale, out Vector3 local, out Quaternion tilt)
        {
            Swing(elapsed, out var shift, out var turn);
            tilt = turn * Quaternion.Euler(RestTurn);
            local = RestGrip + shift - tilt * Vector3.Scale(scale, Grip);
        }
    }
}
