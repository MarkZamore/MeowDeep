using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    public sealed class FloodWater : MonoBehaviour
    {
        const float Interval = 1f;
        const int Damage = 5;
        const float BankStep = .30f, WaterBelowBank = .16f;
        readonly List<MeshCollider> surfaces = new List<MeshCollider>();
        readonly List<(Transform frame, Vector3 center, Vector3 size, float surface)> channels =
            new List<(Transform, Vector3, Vector3, float)>();

        internal static void Prepare(WorldMap map)
        {
            if (map.floor is < 1 or > 5 || map.TryGetComponent<FloodWater>(out _)) return;
            var water = map.gameObject.AddComponent<FloodWater>();
            foreach (var mesh in map.GetComponentsInChildren<MeshFilter>())
                if (mesh.gameObject.layer == LayerMask.NameToLayer("Water") || mesh.name.Contains("_water_"))
                    water.AddSurface(mesh);

            foreach (var pit in map.GetComponentsInChildren<PuzzlePit>())
                if (pit.name.StartsWith("Water recovery ", System.StringComparison.Ordinal))
                    water.AddChannel(pit);
        }

        void AddSurface(MeshFilter mesh)
        {
            if (!mesh.sharedMesh) return;
            var probe = new GameObject("Water surface probe") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            probe.transform.SetParent(mesh.transform, false);
            var shape = probe.AddComponent<MeshCollider>();
            shape.sharedMesh = mesh.sharedMesh;
            shape.excludeLayers = ~0;
            shape.layerOverridePriority = 20;
            surfaces.Add(shape);
        }

        void AddChannel(PuzzlePit pit)
        {
            var original = pit.GetComponent<BoxCollider>();
            var frame = pit.transform;
            var bank = frame.parent.Find("SM_East_bank Support");
            if (!bank || !bank.TryGetComponent<BoxCollider>(out var support)) return;
            float bankTop = frame.InverseTransformPoint(support.bounds.center + Vector3.up * support.bounds.extents.y).y;
            float bottom = bankTop - BankStep;
            float surface = bankTop - WaterBelowBank;

            var floor = new GameObject("Submerged floor");
            floor.transform.SetParent(frame, false);
            var collider = floor.AddComponent<BoxCollider>();
            collider.center = new Vector3(original.center.x, bottom - .09f, original.center.z);
            collider.size = new Vector3(original.size.x + .008f, .18f, original.size.z + .008f);
            channels.Add((frame, original.center, original.size, surface));

            string number = pit.name.Substring("Water recovery ".Length);
            foreach (var mesh in frame.parent.parent.GetComponentsInChildren<MeshRenderer>())
            {
                if (mesh.name != "SM_Chasm_floor_" + number) continue;
                float target = frame.TransformPoint(Vector3.up * surface).y;
                mesh.transform.position += Vector3.up * (target - mesh.bounds.max.y);
                break;
            }
            pit.enabled = false;
            original.enabled = false;
        }

        bool Immersed(Vector3 feet)
        {
            foreach (var (frame, center, size, surface) in channels)
            {
                var local = frame.InverseTransformPoint(feet);
                if (local.y <= surface && local.y >= surface - .4f &&
                    Mathf.Abs(local.x - center.x) <= size.x * .5f &&
                    Mathf.Abs(local.z - center.z) <= size.z * .5f) return true;
            }
            foreach (var shape in surfaces)
            {
                var bounds = shape.bounds;
                if (feet.y > bounds.max.y || feet.y < bounds.min.y - 1.4f ||
                    feet.x < bounds.min.x || feet.x > bounds.max.x || feet.z < bounds.min.z || feet.z > bounds.max.z) continue;
                var above = new Vector3(feet.x, bounds.max.y + .10f, feet.z);
                if (shape.Raycast(new Ray(above, Vector3.down), out var hit, bounds.size.y + .22f) &&
                    feet.y <= hit.point.y && feet.y >= hit.point.y - 1.4f) return true;
            }
            return false;
        }

        internal static void Tick(Expedition game, float dt)
        {
            if (!WorldMap.Current.TryGetComponent<FloodWater>(out var water)) return;
            foreach (var actor in game.State.crew)
            {
                if (actor.hp <= 0 || !water.Immersed(actor.position))
                {
                    actor.waterTime = 0f;
                    continue;
                }
                actor.waterTime += dt;
                if (actor.waterTime < Interval) continue;
                actor.waterTime -= Interval;
                game.Damage(actor.id, Damage);
                if (game.State.transitioning) break;
            }
        }
    }
}
