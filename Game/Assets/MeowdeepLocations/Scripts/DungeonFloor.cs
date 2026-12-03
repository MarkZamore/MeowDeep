using System;
using UnityEngine;

namespace Meowdeep.LevelAssets
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class DungeonFloor : MonoBehaviour
    {
        public int floorNumber;
        public Transform playerSpawn;
        public LocationAnchor[] anchors;

        [Serializable] public sealed class TorchCycle
        {
            public Light light;
            public float[] intensities;
            public float interval;
            public Renderer flame;
            public int[] flameMaterialSlots;
            public Color baseEmission;
            public float referenceIntensity;

            [NonSerialized] MaterialPropertyBlock[] previous, working;
            [NonSerialized] float originalIntensity;
            [NonSerialized] bool hasInitialIntensity;
            static readonly int Emission = Shader.PropertyToID("_EmissionColor");

            public void Prepare(float intensityScale)
            {
                if (light)
                {
                    originalIntensity = light.intensity;
                    hasInitialIntensity = true;
                }
                if (!flame || referenceIntensity <= 0 || flameMaterialSlots == null) return;
                previous = new MaterialPropertyBlock[flameMaterialSlots.Length];
                working = new MaterialPropertyBlock[flameMaterialSlots.Length];
                for (int i = 0; i < flameMaterialSlots.Length; i++)
                {
                    var before = new MaterialPropertyBlock();
                    flame.GetPropertyBlock(before, flameMaterialSlots[i]);
                    previous[i] = before.isEmpty ? null : before;
                    var edit = new MaterialPropertyBlock();
                    if (!before.isEmpty) flame.GetPropertyBlock(edit, flameMaterialSlots[i]);
                    else flame.GetPropertyBlock(edit);
                    working[i] = edit;
                }
                SetEmission(light && light.enabled ? light.intensity / (referenceIntensity * intensityScale) : 0);
            }

            void SetEmission(float ratio)
            {
                if (!flame || working == null) return;
                var c = baseEmission * ratio;
                c.a = baseEmission.a;
                for (int i = 0; i < working.Length; i++)
                {
                    working[i].SetColor(Emission,c);
                    flame.SetPropertyBlock(working[i],flameMaterialSlots[i]);
                }
            }

            public void Tick(float time, float intensityScale)
            {
                if (!light || !light.isActiveAndEnabled) { SetEmission(0); return; }
                if (interval <= 0f || intensities == null || intensities.Length < 2) return;
                float frame = Mathf.Repeat(time / interval, intensities.Length);
                int i = Mathf.FloorToInt(frame);
                float intensity = Mathf.Lerp(intensities[i], intensities[(i + 1) % intensities.Length], frame - i);
                light.intensity = intensity * intensityScale;
                if (referenceIntensity > 0) SetEmission(intensity / referenceIntensity);
            }

            public void Restore()
            {
                if (flame && previous != null)
                    for (int i = 0; i < previous.Length; i++)
                        flame.SetPropertyBlock(previous[i],flameMaterialSlots[i]);
                if (light && hasInitialIntensity && Application.isPlaying) light.intensity = originalIntensity;
                working = null; previous = null; hasInitialIntensity = false;
            }
        }

        public TorchCycle[] torches;
        float torchIntensityScale = 1f;

        internal void SetTorchIntensityScale(float scale) => torchIntensityScale = scale;

        public LocationAnchor FindAnchor(string id)
        {
            if (anchors == null) return null;
            foreach (var anchor in anchors)
                if (anchor && anchor.id == id) return anchor;
            return null;
        }

        void OnEnable()
        {
            if (torches == null) return;
            foreach (var torch in torches) torch?.Prepare(torchIntensityScale);
        }

        void Update()
        {
            if (!Application.IsPlaying(gameObject) || torches == null) return;
            float now = Time.time;
            foreach (var torch in torches) torch?.Tick(now,torchIntensityScale);
        }

        void OnDisable()
        {
            if (torches == null) return;
            foreach (var torch in torches) torch?.Restore();
        }
    }
}
