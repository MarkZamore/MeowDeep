using UnityEditor;
using UnityEngine;

namespace MeowDeep.EditorTools
{
    public static class MerchantPlacement
    {
        public static void PlaceLobby(Transform lobby)
        {
            Physics.SyncTransforms();
            var counter = lobby.Find("Colliders/Furniture_55").GetComponent<BoxCollider>();
            var customer = lobby.Find("InteractionPoints/Interact_Shop");
            Place(lobby, counter, Facing(customer.position - counter.bounds.center), "CatSeller", 2f, 1.10f);
        }

        internal static void PlaceFloor(Transform layout, Transform art, int floor)
        {
            Physics.SyncTransforms();
            var counter = layout.Find($"Artist interior/Floor{floor:00}_interior_{(floor == 2 ? 286 : 1):0000}")
                .GetComponent<MeshCollider>();
            var sign = AlignFloorSign(art, floor);
            counter.gameObject.AddComponent<Station>().kind = StationKind.Shop;
            var forward = Facing(sign.bounds.center - counter.bounds.center);
            float halfDepth = Mathf.Abs(Vector3.Dot(counter.bounds.extents, forward));
            // The rat's apron and paws reach 0.57 m ahead of its feet during idle.
            var seller = Place(layout, counter, forward, "MouseSeller", 1.82f, halfDepth + .64f);
            var lamp = seller.Find("Counter lamp").GetComponent<Light>();
            if (floor == 4)
            {
                // Floor authoring expands this to 1.5 m. The adjacent wall is 1.63 m away.
                lamp.range = .8f;
                lamp.shadows = LightShadows.Hard;
            }
            else lamp.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(lamp);
        }

        internal static MeshRenderer AlignFloorSign(Transform art, int floor)
        {
            var sign = art.Find($"Geometry/F{floor:00}_edit_{(floor == 4 ? 12 : 8):000}")
                .GetComponent<MeshRenderer>();
            // Bounds centres of the evaluated lettering in the artist's stage files.
            var center = floor switch
            {
                1 => new Vector3(49.77377f, .58852f, -20.74174f),
                2 => new Vector3(-17.27375f, .49858f, -2.89929f),
                3 => new Vector3(-11.61832f, .49241f, -5.37500f),
                4 => new Vector3(5.52402f, .47452f, 4.37564f),
                _ => throw new System.ArgumentOutOfRangeException(nameof(floor))
            };
            MoveCenter(sign, center);
            // The Library retains its original enamel mesh. The other plaques come from the updated interiors.
            if (floor == 2)
                MoveCenter(art.Find("Geometry/F02_edit_007").GetComponent<MeshRenderer>(),
                    new Vector3(-17.321f, .49919f, -2.89941f));
            return sign;
        }

        static void MoveCenter(MeshRenderer renderer, Vector3 center)
        {
            var part = renderer.transform;
            part.position += center - renderer.bounds.center;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }

        // The sign can be slightly off-centre. All five desks face a cardinal direction.
        static Vector3 Facing(Vector3 toCustomer) => Mathf.Abs(toCustomer.x) > Mathf.Abs(toCustomer.z)
            ? Vector3.right * Mathf.Sign(toCustomer.x) : Vector3.forward * Mathf.Sign(toCustomer.z);

        static Transform Place(Transform parent, Collider counter, Vector3 forward, string prefab, float height, float offset)
        {
            var feet = counter.bounds.center - forward * offset;
            feet.y = 0;
            var seller = JamAssets.Place($"Assets/MeowdeepMerchants/{prefab}.prefab", feet, parent).transform;
            seller.SetPositionAndRotation(feet, Quaternion.LookRotation(forward));
            PrefabUtility.RecordPrefabInstancePropertyModifications(seller);

            // Looking at the vendor's face and looking at the desk must resolve to the same station.
            var upperBody = counter.gameObject.AddComponent<BoxCollider>();
            upperBody.isTrigger = true;
            upperBody.center = counter.transform.InverseTransformPoint(feet + forward * .16f + Vector3.up * (height * .7f));
            // Each desk mesh is axis-aligned, but its FBX may use local Z for height and non-unit scale.
            var size = counter.transform.InverseTransformVector(seller.TransformVector(new Vector3(.90f, height * .55f, .72f)));
            upperBody.size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            return seller;
        }
    }
}
