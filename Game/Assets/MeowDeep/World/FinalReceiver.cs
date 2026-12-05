using UnityEngine;

namespace MeowDeep
{
    [RequireComponent(typeof(Station))]
    public sealed class FinalReceiver : Mechanism
    {
        [SerializeField] FinalLever[] levers;
        [SerializeField] Vector3 leverPanel;
        [SerializeField] GameObject readyGlow;
        [SerializeField] GameObject[] portalEffects;

        protected override int Pass => 1;
        public Vector3 LeverPanel => leverPanel;

        public void Bind(FinalLever[] numberedLevers, Vector3 panelApproach, GameObject glow, GameObject[] portal)
        {
            levers = numberedLevers;
            leverPanel = panelApproach;
            readyGlow = glow;
            portalEffects = portal;
        }

        internal static bool Allows(Station station, WorldState state) =>
            state.floor != 5 || station.TryGetComponent(out FinalReceiver receiver) &&
            (Expedition.I && Expedition.I.IsHost ? receiver.HasCombination() : receiver.Active);

        // Bit zero is the physical number 1, at the right-hand end of the panel.
        internal static bool Matches(int mask) => mask == 0b011001;

        protected override bool Evaluate(WorldState state, float dt) => HasCombination();

        bool HasCombination()
        {
            int mask = 0;
            for (int i = 0; i < levers.Length; i++)
                if (levers[i].Selected) mask |= 1 << i;
            return Matches(mask);
        }

        protected override void Switched() => readyGlow.SetActive(Active);

        internal void ResetPanel()
        {
            foreach (var lever in levers) lever.TurnOff();
        }

        internal void OpenPortal()
        {
            foreach (var effect in portalEffects)
                effect.SetActive(true);
        }
    }
}
