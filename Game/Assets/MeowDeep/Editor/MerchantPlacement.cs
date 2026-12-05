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
            Place(lobby, counter, customer.position - counter.bounds.center, "CatSeller", 2f);
        }

        internal static void PlaceFloor(Transform layout, Transform art, int floor)
        {
            Physics.SyncTransforms();
            var counter = art.Find($"Geometry/F{floor:00}_edit_{(floor == 4 ? 6 : 2):000}")
                .GetComponent<MeshCollider>();
            var sign = AlignFloorSign(art, floor);
            counter.gameObject.AddComponent<Station>().kind = StationKind.Shop;
            var seller = Place(layout, counter, sign.bounds.center - counter.bounds.center, "MouseSeller", 1.82f);
            if (floor >= 1 && floor <= 3)
            {
                var lamp = seller.Find("Counter lamp").GetComponent<Light>();
                lamp.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(lamp);
            }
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

        static Transform Place(Transform parent, Collider counter, Vector3 toCustomer, string prefab, float height)
        {
            // The sign can be slightly off-centre. All five desks face a cardinal direction.
            var forward = Mathf.Abs(toCustomer.x) > Mathf.Abs(toCustomer.z)
                ? Vector3.right * Mathf.Sign(toCustomer.x) : Vector3.forward * Mathf.Sign(toCustomer.z);
            var feet = counter.bounds.center - forward * 1.10f;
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
