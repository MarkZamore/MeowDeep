using System.Collections.Generic;
using UnityEngine;

namespace MeowDeep
{
    public sealed class FloodWater : MonoBehaviour
    {
        private readonly Dictionary<string,float> nextHarm = new Dictionary<string,float>();
        private void OnTriggerStay(Collider other)
        {
            var session = Expedition.I;
            if (session == null || !session.IsHost) return;
            var actor = other.GetComponentInParent<ActorView>();
            if (actor == null || string.IsNullOrEmpty(actor.Id)) return;
            if (nextHarm.TryGetValue(actor.Id, out float until) && Time.time < until) return;
            nextHarm[actor.Id] = Time.time + 1.25f;
            session.Damage(actor.Id, 8);
        }
    }
}
