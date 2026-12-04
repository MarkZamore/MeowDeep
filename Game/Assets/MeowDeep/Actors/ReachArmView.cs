using UnityEngine;

namespace MeowDeep
{
    // The look of one stretching paw. The object sits at the shoulder with +Z pointing to the hand.
    // the sleeve grows along +Z from the shoulder (its length at scale 1 is restLength);
    // the paw is moved to the hand and keeps its own scale.
    public sealed class ReachArmView : MonoBehaviour
    {
        [Tooltip("Рукав: растягивается по локальной оси +Z от плеча.")]
        [SerializeField] Transform sleeve;
        [Tooltip("Длина рукава при масштабе 1 по оси Z.")]
        [SerializeField, Min(.01f)] float restLength = 1f;
        [Tooltip("Лапа: ставится в точку руки и смотрит вдоль руки.")]
        [SerializeField] Transform paw;
        [Tooltip("Насколько сжимается лапа, когда держит предмет.")]
        [SerializeField, Range(.5f, 1f)] float gripSqueeze = .85f;

        Vector3 sleeveScale = Vector3.one, pawScale = Vector3.one;
        Renderer[] surfaces;
        bool shown = true, measured;

        internal Renderer[] Surfaces
        {
            get
            {
                Measure();
                return surfaces;
            }
        }

        void Awake() => Measure();

        void Measure()
        {
            if (measured) return;
            measured = true;
            if (sleeve) sleeveScale = sleeve.localScale;
            if (paw) pawScale = paw.localScale;
            surfaces = GetComponentsInChildren<Renderer>(true);
        }

        internal void Bind(Transform sleeveTransform, Transform pawTransform)
        {
            sleeve = sleeveTransform;
            paw = pawTransform;
            measured = false;
            Measure();
        }

        public bool IsShown => shown;

        public void Show(bool visible)
        {
            if (shown == visible) return;
            shown = visible;
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(visible);
        }

        public void Pose(Vector3 shoulder, Vector3 hand, ArmGrip grip)
        {
            Measure();
            var path = hand - shoulder;
            float length = path.magnitude;
            var rotation = transform.rotation;
            if (length > .0001f)
            {
                var direction = path / length;
                var up = Mathf.Abs(direction.y) > .995f ? transform.up : Vector3.up;
                rotation = Quaternion.LookRotation(direction, up);
            }
            transform.SetPositionAndRotation(shoulder, rotation);
            // The arms grow with the cat: the world length becomes local units of the scaled arm.
            length /= Mathf.Max(.0001f, transform.lossyScale.z);
            if (sleeve) sleeve.localScale = new Vector3(sleeveScale.x, sleeveScale.y, sleeveScale.z * length / restLength);
            if (paw)
            {
                paw.localPosition = new Vector3(0, 0, length);
                paw.localScale = pawScale * (grip == ArmGrip.None ? 1f : gripSqueeze);
            }
        }
    }
}
