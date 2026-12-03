using UnityEngine;

namespace Meowdeep.LevelAssets
{
    [DisallowMultipleComponent]
    public sealed class LocationAnchor : MonoBehaviour
    {
        [Tooltip("Unique within the floor; independent of the visible object name.")]
        public string id;
        public string role;
        public string sourceName;
        [TextArea] public string sourceProperties;
    }
}
