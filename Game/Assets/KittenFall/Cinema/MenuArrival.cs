using UnityEngine;

namespace MeowDeep
{
    [RequireComponent(typeof(Camera))]
    public sealed class MenuArrival : MonoBehaviour
    {
        public Transform spawn, lead;
        public GameObject left, right;

        const float Pass = .52f, Turn = .77f;
        Camera lens;
        Vector3 start, leadStart;
        Quaternion opening, leadFacing;
        float openingFov;
        bool flying;

        void Awake() => lens = GetComponent<Camera>();

        void LateUpdate()
        {
            if (!flying) Frame(lens, lens.aspect);
        }

        public void Frame(Camera camera, float aspect)
        {
            var aim = Quaternion.LookRotation(spawn.position + Vector3.up * 1.04f - transform.position);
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
            leadStart = lead.position;
            leadFacing = lead.rotation;
        }

        internal void Restore()
        {
            flying = false;
            transform.SetPositionAndRotation(start, opening);
            lens.fieldOfView = openingFov;
            lead.SetPositionAndRotation(leadStart, leadFacing);
            left.SetActive(true);
            right.SetActive(true);
        }

        // All curve handles are metres in the hall, looking towards the trio from the menu.
        internal float Sample(float t)
        {
            var hall = spawn.rotation * Quaternion.Euler(0, 180, 0);
            Vector3 At(float x, float y, float z) => spawn.position + hall * new Vector3(x, y, z);
            float eye = ActorTuning.StandingEye + .025f;
            var passEnd = At(.82f, eye, 3.05f);
            var turnEnd = At(0, eye, 2.82f);
            float settle = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / Pass));
            lead.SetPositionAndRotation(Vector3.Lerp(leadStart, spawn.position, settle),
                Quaternion.Slerp(leadFacing, spawn.rotation, settle));
            lens.fieldOfView = Mathf.Lerp(openingFov, ActorTuning.PlayerFieldOfView, settle);

            if (t < Pass)
            {
                float u = t / Pass;
                transform.SetPositionAndRotation(Bezier(start, start, At(.82f, eye, .70f), passEnd, u),
                    Quaternion.Slerp(opening, hall, settle));
                return 0;
            }

            if (left.activeSelf) left.SetActive(false);
            if (right.activeSelf) right.SetActive(false);
            if (t < Turn)
            {
                float u = (t - Pass) / (Turn - Pass);
                transform.SetPositionAndRotation(Bezier(passEnd, At(.82f, eye, 4.1f), At(0, eye, 3.95f), turnEnd, u),
                    hall * Quaternion.Euler(0, -180f * Mathf.SmoothStep(0, 1, u), 0));
                return 0;
            }

            float approach = (t - Turn) / (1 - Turn);
            var eyePosition = At(0, eye, -ActorTuning.FaceAhead);
            transform.SetPositionAndRotation(Vector3.Lerp(turnEnd, eyePosition, approach), spawn.rotation);
            // Cover the cut while the back of the head fills the lens, before the near plane crosses the fur.
            float distance = Vector3.Dot(transform.position - spawn.position, -(spawn.forward));
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, .32f, distance));
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        {
            float v = 1 - u;
            return v*v*v*a + 3*v*v*u*b + 3*v*u*u*c + u*u*u*d;
        }
    }
}
