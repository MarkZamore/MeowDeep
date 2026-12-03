using UnityEngine;

namespace MeowDeep
{
    [RequireComponent(typeof(Camera))]
    public sealed class MenuArrival : MonoBehaviour
    {
        public Transform spawn, lead;
        public GameObject left, right;
        public Light portraitLight;

        const float PassSeconds = 1.7f, TurnSeconds = 3.4f, ApproachSeconds = 1.25f;
        internal const float Duration = PassSeconds + TurnSeconds + ApproachSeconds;
        Camera lens;
        Vector3 start, leadStart;
        Quaternion opening, leadFacing;
        float openingFov, lightIntensity;
        bool flying;

        void Awake() => lens = GetComponent<Camera>();

        void LateUpdate()
        {
            if (!flying) Frame(lens, lens.aspect);
        }

        public void Frame(Camera camera, float aspect)
        {
            var aim = Quaternion.LookRotation(spawn.position + Vector3.up * 1.46f - transform.position);
            // Keep the lead in the same part of the window as the menu column changes width.
            float pan = Mathf.Atan(.31f * aspect * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad));
            transform.rotation = Quaternion.AngleAxis(-pan * Mathf.Rad2Deg, Vector3.up) * aim;
        }

        internal void Begin()
        {
            flying = true;
            start = transform.position;
            opening = transform.rotation;
            openingFov = lens.fieldOfView;
            lightIntensity = portraitLight.intensity;
            leadStart = lead.position;
            leadFacing = lead.rotation;
        }

        internal void Restore()
        {
            flying = false;
            transform.SetPositionAndRotation(start, opening);
            lens.fieldOfView = openingFov;
            portraitLight.intensity = lightIntensity;
            lead.SetPositionAndRotation(leadStart, leadFacing);
            left.SetActive(true);
            right.SetActive(true);
        }

        // Distances are in metres in the hall, looking towards the trio from the menu.
        internal float Sample(float seconds)
        {
            var hall = spawn.rotation * Quaternion.Euler(0, 180, 0);
            Vector3 At(float x, float y, float z) => spawn.position + hall * new Vector3(x, y, z);
            Vector3 forward = hall * Vector3.forward;
            float eye = ActorTuning.StandingEye + .025f;
            const float radius = 1f;
            var passEnd = At(.78f, eye, 3.2f);
            float arcSpeed = Mathf.PI * radius / TurnSeconds;
            float settle = Mathf.SmoothStep(0, 1, seconds / PassSeconds);
            lead.SetPositionAndRotation(Vector3.Lerp(leadStart, spawn.position, settle),
                Quaternion.Slerp(leadFacing, spawn.rotation, settle));
            portraitLight.intensity = (1 - settle) * lightIntensity;
            lens.fieldOfView = Mathf.Lerp(openingFov, ActorTuning.PlayerFieldOfView, settle);

            if (seconds < PassSeconds)
            {
                // Match the incoming speed and tangent to the semicircle at its entrance.
                var handle = passEnd - forward * (arcSpeed * PassSeconds / 3);
                transform.SetPositionAndRotation(Bezier(start, start, handle, passEnd, seconds / PassSeconds),
                    Quaternion.Slerp(opening, hall, settle));
                return 0;
            }

            if (left.activeSelf) left.SetActive(false);
            if (right.activeSelf) right.SetActive(false);
            float turn = (seconds - PassSeconds) / TurnSeconds;
            if (turn < 1)
            {
                float angle = turn * Mathf.PI;
                var offset = new Vector3(Mathf.Cos(angle) - 1, 0, Mathf.Sin(angle)) * radius;
                // Ease the gaze separately: zero angular speed at either end, below 80 degrees/s at the apex.
                float yaw = -180 * Mathf.SmoothStep(0, 1, turn);
                transform.SetPositionAndRotation(passEnd + hall * offset, hall * Quaternion.Euler(0, yaw, 0));
                return 0;
            }

            float approach = Mathf.Clamp01((seconds - PassSeconds - TurnSeconds) / ApproachSeconds);
            var turnEnd = passEnd - (hall * Vector3.right) * (2 * radius);
            var exitHandle = turnEnd - forward * (arcSpeed * ApproachSeconds / 3);
            var eyes = At(0, eye, -ActorTuning.FaceAhead);
            transform.SetPositionAndRotation(Bezier(turnEnd, exitHandle, eyes, eyes, approach), spawn.rotation);
            // Cover the cut while the back of the head fills the lens, before the near plane crosses the fur.
            float distance = Vector3.Dot(transform.position - spawn.position, -spawn.forward);
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, .32f, distance));
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        {
            float v = 1 - u;
            return v*v*v*a + 3*v*v*u*b + 3*v*u*u*c + u*u*u*d;
        }
    }
}
