using UnityEngine;

namespace MeowDeep
{
    // The altar ritual of the fifth floor on the host. Any living cat in the altar hall answers it: by voice, which
    // reaches the host as a command in PilotInput, or with a chat line of one word. The speech test room has the same
    // altar for practice.
    public sealed partial class Expedition
    {
        static int RollRitualWord(int count) => Random.Range(0, count);

        internal void HearRitual(CrewMember actor, VoiceCommand command)
        {
            if (!IsHost || !RadioLink.CanAdvance || State.transitioning || State.phase != "Dungeon" && !RitualRules.Practice(State) ||
                actor == null || actor.hp <= 0 || !VoiceLexicon.IsRitual(command) || !InScene) return;
            var map = WorldMap.Current;
            if (!RitualRules.Hears(actor.position, Home(map, 6))) return;
            var answer = command == VoiceCommand.Begin
                ? RitualRules.Begin(State, RollRitualWord)
                : RitualRules.Hear(State, VoiceLexicon.RitualWord(command), RollRitualWord);
            if (answer == RitualRules.Answer.Ignored) return;
            if (answer == RitualRules.Answer.Completed)
            {
                // The last artifact rests on the central pedestal of the altar.
                var key = Item(6);
                if (key != null)
                {
                    key.position = Home(map, 6);
                    key.rotation = Quaternion.identity;
                    key.velocity = key.spin = Vector3.zero;
                    key.loose = false;
                }
            }
            BroadcastSoon();
        }

        // A chat line the host routes: a line of one word answers the altar, any longer line is talk.
        internal void HearChat(string id, string text)
        {
            if (!IsHost || !RitualRules.Awake(State)) return;
            var command = VoiceLexicon.MatchRitual(text);
            if (command != VoiceCommand.None) HearRitual(State.Find(id), command);
        }

        // The console's "artifact unlock" on the fifth floor: the ritual counts as done.
        internal bool CompleteRitual()
        {
            if (!IsHost || !RitualRules.Complete(State)) return false;
            var key = Item(6);
            if (key != null && InScene) key.position = Home(WorldMap.Current, 6);
            BroadcastSoon();
            return true;
        }
    }
}
