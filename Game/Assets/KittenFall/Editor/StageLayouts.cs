using UnityEngine;

namespace MeowDeep.EditorTools
{
    internal static class StageLayouts
    {
        internal const string LabPath = "Assets/Rooms/Floor1/LabLayout.prefab";

        internal static GameObject Build(int floor)
        {
            if (floor == 1)
            {
                var lab = new GameObject("LabLayout");
                for (int i = 0; i < StageKits.RoomNames.Length; i++)
                {
                    string path = $"Assets/Rooms/Floor1/{StageKits.RoomNames[i]}.prefab";
                    JamAssets.Place(path, Vector3.right * StageKits.RoomCentres[i], lab.transform);
                }
                JamAssets.SavePrefab(lab, LabPath);
            }
            return ArtistFloors.BuildLayout(floor);
        }
    }
}
