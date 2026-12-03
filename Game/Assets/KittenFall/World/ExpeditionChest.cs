using UnityEngine;

namespace MeowDeep
{
    public sealed class ExpeditionChest : MonoBehaviour
    {
        public Transform lid;

        public static bool Open(WorldState state, CrewMember actor, int index, int chestCount,
            System.Func<string, bool> wakeMimic)
        {
            if (index < 0 || index >= chestCount || index >= 32 || !actor.CanAct) return false;
            int bit = 1 << index;
            if ((state.openedChests & bit) != 0) return false;
            if (index == state.mimicChestIndex)
            {
                if (!wakeMimic(actor.id)) return false;
            }
            else if (actor.coins < int.MaxValue) actor.coins++;
            state.openedChests |= bit;
            return true;
        }

        internal void Show(bool opened, bool mimic)
        {
            bool visible = !(opened && mimic);
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (!visible) return;
            var rotation = opened ? Quaternion.Euler(100,0,0) : Quaternion.identity;
            lid.localRotation = Quaternion.RotateTowards(lid.localRotation, rotation, 240f * Time.deltaTime);
        }
    }
}
