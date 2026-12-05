using UnityEngine;

namespace MeowDeep
{
    // A capsule that returns fallen cats. Place the Incubator prefab on a floor; its Station
    // (kind Incubator) makes it a target for the interact key. The host reads the price and the cradle.
    public sealed class Incubator : MonoBehaviour
    {
        [Tooltip("Coins to activate this floor's checkpoint for the whole crew.")]
        [Min(0)] public int price = 1;
        [Tooltip("Where the returned cat stands, in the capsule's local space (feet).")]
        public Vector3 cradle = new Vector3(0, .02f, 0);
        [Tooltip("Optional light that pulses while the checkpoint is active.")]
        public Light glow;

        public int Price => Mathf.Max(0, price);
        public Vector3 Cradle => transform.TransformPoint(cradle);
        // The returned cat faces out of the capsule along its forward axis.
        public float Facing => transform.eulerAngles.y;

        [Tooltip("Share of its own glow a capsule keeps before anyone has paid for it.")]
        [Range(0f, 1f)] public float dormantGlow = .02f;

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        Renderer[] lamps = System.Array.Empty<Renderer>();
        Color[][] lampColors = System.Array.Empty<Color[]>();
        MaterialPropertyBlock block;
        int shown = -1;

        void Start() => FindLamps();

        // The glowing parts of the capsule: its own model and the artist's capsule built into the floor, which sits
        // inside this station's colliders. They stay dark until a cat pays, so an unpaid capsule never looks switched on.
        void FindLamps()
        {
            var colliders = GetComponents<Collider>();
            var box = new Bounds(transform.position, Vector3.zero);
            foreach (var part in colliders) box.Encapsulate(part.bounds);
            box.Expand(.3f);
            var found = new System.Collections.Generic.List<Renderer>();
            var scene = gameObject.scene;
            foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (renderer.gameObject.scene != scene || renderer is ParticleSystemRenderer || !Glows(renderer)) continue;
                bool own = renderer.transform.IsChildOf(transform);
                if (own || colliders.Length > 0 && box.Contains(renderer.bounds.min) && box.Contains(renderer.bounds.max))
                    found.Add(renderer);
            }
            lamps = found.ToArray();
            lampColors = new Color[lamps.Length][];
            for (int i = 0; i < lamps.Length; i++)
            {
                var materials = lamps[i].sharedMaterials;
                lampColors[i] = new Color[materials.Length];
                for (int m = 0; m < materials.Length; m++)
                    lampColors[i][m] = materials[m] && materials[m].HasProperty(EmissionColor)
                        ? materials[m].GetColor(EmissionColor) : Color.black;
            }
            shown = -1;
        }

        static bool Glows(Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
                if (material && material.HasProperty(EmissionColor) && material.IsKeywordEnabled("_EMISSION") &&
                    material.GetColor(EmissionColor).maxColorComponent > .01f) return true;
            return false;
        }

        void Show(bool lit)
        {
            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i]) continue;
                if (lit)
                {
                    lamps[i].SetPropertyBlock(null);
                    continue;
                }
                for (int m = 0; m < lampColors[i].Length; m++)
                {
                    block.Clear();
                    block.SetColor(EmissionColor, lampColors[i][m] * dormantGlow);
                    lamps[i].SetPropertyBlock(block, m);
                }
            }
            shown = lit ? 1 : 0;
        }

        void Update()
        {
            var game = Expedition.I;
            bool armed = game && game.State.incubatorActive &&
                (game.State.incubatorPoint - Cradle).sqrMagnitude < .01f;
            if (shown != (armed ? 1 : 0)) Show(armed);
            if (!glow) return;
            glow.enabled = armed;
            if (armed) glow.intensity = 1.2f + .5f * Mathf.Sin(Time.time * 3f);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(.4f, 1f, .85f, .8f);
            var feet = Cradle;
            Gizmos.DrawWireSphere(feet + Vector3.up * .25f, .25f);
            Gizmos.DrawLine(feet + Vector3.up * .25f, feet + Vector3.up * .25f + transform.forward * .6f);
        }
    }
}
