using UnityEngine;

namespace MeowDeep.PuzzleRooms
{
    [DisallowMultipleComponent, RequireComponent(typeof(PuzzlePedestal)), DefaultExecutionOrder(120)]
    public sealed class PuzzleDomeBinding : MonoBehaviour
    {
        [SerializeField] GameObject dome;
        [SerializeField] Collider shield;
        PuzzlePedestal pedestal;
        public GameObject Dome => dome;
        public Collider Shield => shield;

        void OnEnable()
        {
            pedestal = GetComponent<PuzzlePedestal>();
            Present();
        }

        // PuzzlePedestal.Active is latched by the host and mirrored by Mechanism on guests.
        void LateUpdate() => Present();

        void Present()
        {
            bool closed = !pedestal.Active;
            if (dome && dome.activeSelf != closed) dome.SetActive(closed);
            if (shield && shield.enabled != closed) shield.enabled = closed;
        }
    }
}
