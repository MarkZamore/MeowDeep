using System;
using System.Collections.Generic;
using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    // Something a spoken command can operate. The host picks the target and changes WorldState;
    // every Player then shows the result from the snapshot.
    public interface IVoiceTarget
    {
        Vector3 VoicePoint { get; }
        bool Accepts(WorldState state, VoiceCommand command);
        void Obey(WorldState state, VoiceCommand command, CrewMember speaker);
    }

    public static class VoiceTargets
    {
        static readonly List<IVoiceTarget> active = new List<IVoiceTarget>();
        public static IReadOnlyList<IVoiceTarget> Active => active;
        public static void Add(IVoiceTarget target) { if (!active.Contains(target)) active.Add(target); }
        public static void Remove(IVoiceTarget target) => active.Remove(target);
    }

    // A puzzle element that answers a pair of spoken commands: a lamp for "свет" and "погаси",
    // a grate for "подними" and "опусти", or anything that toggles on one word such as "мяу".
    // Place it with a unique index (0..31) per scene. It shows its state with lights, renderers and an optional LocationMotion.
    public sealed class VoiceSwitch : MonoBehaviour, IVoiceTarget
    {
        public int index;
        public bool startsOn;
        public VoiceCommand onCommand = VoiceCommand.Light, offCommand = VoiceCommand.Dark, toggleCommand = VoiceCommand.None;
        public Light[] lights = Array.Empty<Light>();
        public Renderer[] glowWhenOn = Array.Empty<Renderer>();
        public LocationMotion motion;
        [Tooltip("Optional point the speaker must face. Defaults to this transform.")]
        public Transform aim;
        float shown = -1;
        float[] intensities = Array.Empty<float>();

        public Vector3 VoicePoint => aim ? aim.position : transform.position;

        public bool IsOn(WorldState state) => startsOn ^ (index is >= 0 and < 32 && (state.voiceSwitches & (1 << index)) != 0);

        public bool Accepts(WorldState state, VoiceCommand command)
        {
            if (command == VoiceCommand.None || index is < 0 or >= 32) return false;
            if (command == toggleCommand) return true;
            bool on = IsOn(state);
            return command == onCommand && !on || command == offCommand && on;
        }

        public void Obey(WorldState state, VoiceCommand command, CrewMember speaker)
        {
            if (Accepts(state, command)) state.voiceSwitches ^= 1 << index;
        }

        void Awake()
        {
            intensities = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) intensities[i] = lights[i] ? lights[i].intensity : 0;
        }

        void OnEnable() => VoiceTargets.Add(this);
        void OnDisable() => VoiceTargets.Remove(this);

        void Update()
        {
            var game = Expedition.I;
            if (!game || game.State.scene != gameObject.scene.name) return;
            float target = IsOn(game.State) ? 1 : 0;
            if (shown == target) return;
            shown = shown < 0 ? target : Mathf.MoveTowards(shown, target, Time.deltaTime * 4);
            for (int i = 0; i < lights.Length; i++)
            {
                if (!lights[i]) continue;
                lights[i].intensity = intensities[i] * shown;
                lights[i].enabled = shown > 0;
            }
            foreach (var glow in glowWhenOn) if (glow) glow.enabled = target > 0;
            if (motion) motion.SetOpenFraction(shown);
        }
    }
}
