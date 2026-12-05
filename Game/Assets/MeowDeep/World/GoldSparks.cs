using UnityEngine;

namespace MeowDeep
{
    internal static class GoldSparks
    {
        internal static readonly Color Gold = new Color(1f, .75f, .37f, .88f);

        internal static ParticleSystem Create(Transform parent, string name, bool orbit, out Material material)
        {
            var node = new GameObject(name);
            node.SetActive(false);
            node.transform.SetParent(parent, false);
            var sparks = node.AddComponent<ParticleSystem>();
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = orbit;
            main.duration = .8f;
            main.simulationSpace = orbit ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.maxParticles = orbit ? 3 : 10;
            main.startLifetime = orbit ? 1f : new ParticleSystem.MinMaxCurve(.36f, .65f);
            main.startSize = 1f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.enabled = false;
            material = new Material(Resources.Load<Shader>("MeowDeep/GoldSparks"));
            var renderer = sparks.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            return sparks;
        }
    }
}
