using UnityEngine;

namespace MeowDeep
{
    // A floor of identical tiles with one hidden safe route. A crate whose centre leaves the route while it is
    // over the field vanishes and comes back to where it started; cats walk anywhere. The field and every
    // route cell are plain child objects: their position, rotation and scale give a unit box, so the route is
    // reshaped by moving, scaling or duplicating cells in the Editor. Only the host moves the crates.
    [DisallowMultipleComponent]
    public sealed class CrateRoute : MonoBehaviour
    {
        [Tooltip("Поле головоломки: дочерний объект, его позиция, поворот и масштаб задают коробку поля.")]
        [SerializeField] Transform field;
        [Tooltip("Маршрут: каждый дочерний объект этого объекта - клетка. Позиция, поворот и масштаб задают её " +
            "прямоугольник на полу, высота не учитывается. Порядок клеток - порядок пути на бумаге с подсказкой.")]
        [SerializeField] Transform route;
        [Tooltip("Запас у края клетки, м: ящик ещё на маршруте, пока его центр не дальше этого от клетки.")]
        [SerializeField, Min(0f)] float slack = .05f;

        public Transform Field => field;
        public Transform Route => route;

        static bool Simulated => !Expedition.I || Expedition.I.IsHost;

        internal void Bind(Transform field, Transform route)
        {
            this.field = field;
            this.route = route;
        }

        void FixedUpdate()
        {
            if (Simulated) Sweep();
        }

        // Host: every loose prop of this scene that strayed off the route goes back to its start.
        internal int Sweep()
        {
            int sent = 0;
            var props = PhysicsProp.Live;
            for (int i = props.Count - 1; i >= 0; i--)
            {
                var prop = props[i];
                if (!prop || prop.gameObject.scene != gameObject.scene || !prop.Loose || prop.Body.isKinematic) continue;
                if (!Strays(prop.Body.position)) continue;
                prop.ReturnToStart();
                sent++;
            }
            return sent;
        }

        // A point over the field but outside every route cell.
        public bool Strays(Vector3 point) => InField(point) && !OnRoute(point);

        public bool InField(Vector3 point)
        {
            if (!field) return false;
            var local = field.InverseTransformPoint(point);
            return Mathf.Abs(local.x) <= .5f && Mathf.Abs(local.y) <= .5f && Mathf.Abs(local.z) <= .5f;
        }

        public bool OnRoute(Vector3 point)
        {
            if (!route) return false;
            foreach (Transform cell in route)
            {
                if (!cell.gameObject.activeInHierarchy) continue;
                var local = cell.InverseTransformPoint(point);
                var scale = cell.lossyScale;
                float marginX = slack / Mathf.Max(.0001f, Mathf.Abs(scale.x));
                float marginZ = slack / Mathf.Max(.0001f, Mathf.Abs(scale.z));
                if (Mathf.Abs(local.x) <= .5f + marginX && Mathf.Abs(local.z) <= .5f + marginZ) return true;
            }
            return false;
        }

        void OnDrawGizmos()
        {
            if (field)
            {
                Gizmos.matrix = field.localToWorldMatrix;
                Gizmos.color = new Color(1f, .85f, .2f, .7f);
                Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            }
            if (!route) return;
            Gizmos.color = new Color(.2f, 1f, .4f, .35f);
            foreach (Transform cell in route)
            {
                Gizmos.matrix = cell.localToWorldMatrix;
                Gizmos.DrawCube(Vector3.zero, new Vector3(1f, .02f, 1f));
            }
        }
    }
}
