using UnityEngine;

namespace MeowDeep
{
    [RequireComponent(typeof(Camera))]
    public sealed class MenuArrival : MonoBehaviour
    {
        public Transform spawn, lead;
        public GameObject left, right;
        public Light portraitLight;

        const float Speed = 3.30f;
        const int SamplesPerSegment = 96, Segments = 5;
        readonly float[] distances = new float[SamplesPerSegment * Segments + 1];
        readonly Vector3[] handles = new Vector3[Segments * 3 + 1];
        internal float Duration => distances[distances.Length - 1] / Speed;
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
            BuildPath();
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

        void BuildPath()
        {
            var hall = spawn.rotation * Quaternion.Euler(0, 180, 0);
            float eye = ActorTuning.StandingEye + .025f;
            Vector3 At(float x, float z) => spawn.position + hall * new Vector3(x, eye, z);

            // The outbound leg fits between the cats. Beyond them the path opens into a rounded bowl.
            handles[0] = start;
            handles[1] = Vector3.Lerp(start, At(.45f, .2f), .45f);
            handles[2] = At(.45f, .2f);
            handles[3] = At(.68f, 1.4f);
            handles[4] = At(.91f, 2.6f);
            handles[5] = At(1.42f, 4.38f);
            handles[6] = At(-.20f, 4.38f);
            handles[7] = At(-1.54f, 4.38f);
            handles[8] = At(-1.82f, 3.60f);
            handles[9] = At(-1.15f, 2.84f);
            // Converge onto the spine before the final straight shot through the back of the head.
            handles[10] = At(-.48f, 2.08f);
            handles[11] = At(0, 1.85f);
            handles[12] = At(0, 1.30f);
            handles[15] = At(0, -ActorTuning.FaceAhead);
            handles[13] = Vector3.Lerp(handles[12], handles[15], 1f / 3);
            handles[14] = Vector3.Lerp(handles[12], handles[15], 2f / 3);

            Vector3 previous = start;
            for (int i = 1; i < distances.Length; i++)
            {
                Vector3 next = Position(i);
                distances[i] = distances[i - 1] + Vector3.Distance(previous, next);
                previous = next;
            }
        }

        Vector3 Position(float sample)
        {
            float parameter = sample / SamplesPerSegment;
            int segment = Mathf.Min((int)parameter, Segments - 1);
            int i = segment * 3;
            return Bezier(handles[i], handles[i + 1], handles[i + 2], handles[i + 3], parameter - segment);
        }

        internal float Sample(float seconds)
        {
            float distance = Mathf.Clamp(seconds * Speed, 0, distances[distances.Length - 1]);
            int index = System.Array.BinarySearch(distances, distance);
            if (index < 0) index = ~index;
            index = Mathf.Clamp(index, 1, distances.Length - 1);
            float fraction = Mathf.InverseLerp(distances[index - 1], distances[index], distance);
            var position = Position(index - 1 + fraction);

            float pass = distances[SamplesPerSegment];
            float settle = Mathf.SmoothStep(0, 1, distance / pass);
            lead.SetPositionAndRotation(Vector3.Lerp(leadStart, spawn.position, settle),
                Quaternion.Slerp(leadFacing, spawn.rotation, settle));
            portraitLight.intensity = (1 - settle) * lightIntensity;
            lens.fieldOfView = Mathf.Lerp(openingFov, ActorTuning.PlayerFieldOfView, settle);

            var forward = spawn.rotation * Quaternion.Euler(0, 180, 0);
            var gaze = Quaternion.Slerp(opening, forward, settle);
            float turn = Mathf.InverseLerp(pass, distances[4 * SamplesPerSegment], distance);
            gaze *= Quaternion.Euler(0, -180 * Mathf.SmoothStep(0, 1, turn), 0);
            transform.SetPositionAndRotation(position, gaze);
            if (Vector3.Dot(position - right.transform.position, -spawn.forward) > .4f)
            {
                left.SetActive(false);
                right.SetActive(false);
            }
            if (distance < distances[4 * SamplesPerSegment]) return 0;
            float behind = Vector3.Dot(position - spawn.position, -spawn.forward);
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.65f, .32f, behind));
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u)
        {
            float v = 1 - u;
            return v*v*v*a + 3*v*v*u*b + 3*v*u*u*c + u*u*u*d;
        }
    }
}
