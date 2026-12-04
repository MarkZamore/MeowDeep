using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    // A chasm that belongs to a puzzle prefab rather than to the floor art, so it moves with the prefab.
    // The box collider on this object is the pit: a cat whose feet sink into it either comes back to where it
    // last stood or, if the pit is lethal, falls like into a pit of the floor. Crates and items that fall in
    // return to their start. Keep the top of the box below the surfaces the cats walk on.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class PuzzlePit : MonoBehaviour
    {
        [Tooltip("Падение убивает кота до следующего этажа, как яма этажа. Выключено - кот возвращается туда, где стоял.")]
        [SerializeField] bool lethal;

        static readonly List<PuzzlePit> live = new List<PuzzlePit>();
        BoxCollider box;

        public bool Lethal
        {
            get => lethal;
            set => lethal = value;
        }

        public static bool Any => live.Count > 0;

        BoxCollider Box => box ? box : box = GetComponent<BoxCollider>();

        void Awake()
        {
            // The pit is a volume, not a wall: crates fall into it, rays and paws pass through.
            Box.isTrigger = true;
        }

        void OnEnable() => live.Add(this);
        void OnDisable() => live.Remove(this);

        // includeSpaceAbove also counts the column of air over the pit, for bodies still falling into it.
        public bool Holds(Vector3 point, bool includeSpaceAbove = false)
        {
            if (!Box.enabled) return false;
            var local = transform.InverseTransformPoint(point) - Box.center;
            var half = Box.size * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z &&
                local.y >= -half.y && (includeSpaceAbove || local.y <= half.y);
        }

        // The first puzzle pit around the point, lethal ones first.
        public static PuzzlePit At(Vector3 point, bool includeSpaceAbove = false)
        {
            PuzzlePit found = null;
            foreach (var pit in live)
                if (pit && pit.Holds(point, includeSpaceAbove) && (!found || pit.lethal && !found.lethal)) found = pit;
            return found;
        }

        void OnDrawGizmos()
        {
            var shape = GetComponent<BoxCollider>();
            if (!shape) return;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = lethal ? new Color(1f, .2f, .1f, .35f) : new Color(.2f, .5f, 1f, .25f);
            Gizmos.DrawCube(shape.center, shape.size);
        }
    }
}
