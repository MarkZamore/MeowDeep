using UnityEngine;

namespace MeowDeep
{
    public sealed class ExpeditionChest : MonoBehaviour
    {
        public Transform lid, contents;
        public Vector3 hingeAxis = Vector3.right;
        GameObject keyView, gearView;
        string shownGear;

        GameObject DisplayItem(string kind, Vector3 offset)
        {
            var prefab = Resources.Load<GameObject>("MeowDeep/" + LootKinds.Find(kind).visual);
            var item = Instantiate(prefab, contents, false);
            item.transform.localPosition = offset;
            item.transform.localRotation = Quaternion.Euler(0, 18f, 0);
            item.transform.localScale *= .62f;
            return item;
        }

        internal void Show(WorldState state, int index)
        {
            bool opened = ChestRules.Opened(state, index);
            bool visible = !(opened && index == state.mimicChestIndex);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible) return;
            var rotation = opened ? Quaternion.AngleAxis(100f, hingeAxis) : Quaternion.identity;
            lid.localRotation = Quaternion.RotateTowards(lid.localRotation, rotation, 240f * Time.deltaTime);
            int key = ChestRules.KeyAt(state, index);
            bool showKey = opened && key >= 0 && KeyRules.KeyShown(state, key, true);
            if (showKey && !keyView) keyView = DisplayItem(LootKinds.GateKey, Vector3.left * .20f);
            if (keyView && keyView.activeSelf != showKey) keyView.SetActive(showKey);
            string gear = ChestRules.AvailableGear(state, index);
            if (gear != shownGear)
            {
                if (gearView) { gearView.SetActive(false); Destroy(gearView); }
                gearView = gear == null ? null : DisplayItem(gear, Vector3.right * .20f + Vector3.up * .12f);
                shownGear = gear;
            }
        }
    }
}
