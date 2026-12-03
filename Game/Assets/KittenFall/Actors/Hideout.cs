using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    [DisallowMultipleComponent]
    public sealed class Hideout : MonoBehaviour
    {
        public BoxCollider roof;
        internal static readonly List<Hideout> Active = new List<Hideout>();

        void OnEnable()
        {
            if (!roof)
            {
                float largest = 0f;
                foreach (var box in GetComponentsInChildren<BoxCollider>())
                {
                    Vector3 size = box.bounds.size;
                    float area = size.x * size.z;
                    if (area <= largest || size.y >= Mathf.Min(size.x, size.z)) continue;
                    largest = area;
                    roof = box;
                }
            }
            Active.Add(this);
        }

        void OnDisable() => Active.Remove(this);

        public bool Covers(Vector3 feet)
        {
            if (!roof || !roof.enabled) return false;
            Vector3 p = roof.transform.InverseTransformPoint(feet) - roof.center;
            Vector3 half = roof.size * .5f;
            Vector3 scale = roof.transform.lossyScale;
            // Measure the edge margin in world metres even on a scaled prefab.
            return Mathf.Abs(p.x) <= half.x - ActorTuning.HideMargin / Mathf.Abs(scale.x)
                && Mathf.Abs(p.z) <= half.z - ActorTuning.HideMargin / Mathf.Abs(scale.z)
                && p.y < -half.y && (-half.y - p.y) * Mathf.Abs(scale.y) <= 1.65f;
        }

        internal static bool Safe(Vector3 feet)
        {
            foreach (var table in Active)
                if (table.Covers(feet)) return true;
            return false;
        }
    }
}
