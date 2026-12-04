using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MeowDeep
{
    public sealed partial class DirectorConsole
    {
        const string ObjectsHelp = "obj look | list [planks|chests|props] | reset [ID]";
        readonly RaycastHit[] objectHits = new RaycastHit[64];

        string Objects(string[] words, string op)
        {
            if (words.Length == 1 || words.Length == 2 && op == "look")
            {
                var collider = AimedObject();
                if (!collider) return "Под прицелом нет объекта.";
                var prop = collider.GetComponentInParent<PhysicsProp>();
                var chest = collider.GetComponentInParent<ExpeditionChest>();
                string target = prop ? PropDescription(prop) : chest ? ChestDescription(chest) :
                    $"{collider.name} @ {collider.transform.position:F2}";
                return $"{target}\nКоллайдер {collider.GetType().Name}, размер {collider.bounds.size:F2} м.";
            }

            if (op == "list" && words.Length is 2 or 3)
                return ListObjects(words.Length == 2 ? "" : words[2].ToLowerInvariant());
            if (op == "reset" && words.Length is 2 or 3)
            {
                if (!Game.IsHost) return HostOnly;
                PhysicsProp prop;
                if (words.Length == 3)
                {
                    if (!int.TryParse(words[2], out int id) || id < 1) return "Укажите ID из obj list props.";
                    prop = PhysicsProp.Find(id);
                }
                else prop = AimedObject()?.GetComponentInParent<PhysicsProp>();
                if (!prop || !prop.Loose || prop.gameObject.scene != WorldMap.Current.gameObject.scene)
                    return "Укажите подвижный реквизит под прицелом или его ID из списка.";
                foreach (var actor in Game.State.crew)
                    if (Grips(actor.leftArm, prop.Id) || Grips(actor.rightArm, prop.Id))
                        ActorStage.Body(actor)?.Arms?.Release(actor);
                prop.ReturnToStart();
                PhysicsProp.Capture(Game.State);
                Game.BroadcastSoon();
                return "Возвращён на место. " + PropDescription(prop);
            }
            return ObjectsHelp;
        }

        string ListObjects(string kind)
        {
            if (kind is not ("" or "planks" or "chests" or "props")) return ObjectsHelp;
            var map = WorldMap.Current;
            var result = new List<string>();
            if (kind != "chests")
            {
                var props = PhysicsProp.Live.Where(prop => prop.Loose && prop.gameObject.scene == map.gameObject.scene);
                if (kind != "props") props = props.Where(prop => prop.Beam);
                result.AddRange(props.OrderBy(prop => prop.Id).Select(PropDescription));
            }
            if (kind is "" or "chests") result.AddRange(map.chests.Where(chest => chest).Select(ChestDescription));
            return result.Count == 0 ? "В этой сцене нет таких объектов." : string.Join("\n", result);
        }

        static string PropDescription(PhysicsProp prop) => $"#{prop.Id} {prop.name} @ {prop.Body.position:F2}, {prop.Weight:0.#} кг";
        static string ChestDescription(ExpeditionChest chest) =>
            $"{chest.name} @ {chest.transform.position:F2}" + (chest.gameObject.activeInHierarchy ? "" : " (скрыт)");
        static bool Grips(ArmState arm, int id) => arm.grip == ArmGrip.Prop && arm.target == id;

        Collider AimedObject()
        {
            var camera = ActorStage.PlayerCamera;
            if (!camera) return null;
            int count = Physics.RaycastNonAlloc(camera.transform.position, camera.transform.forward, objectHits, 15f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Collider result = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = objectHits[i];
                if (hit.distance >= nearest) continue;
                var cat = hit.collider.GetComponentInParent<ActorView>();
                if (cat && cat.Id == Game.LocalId) continue;
                result = hit.collider;
                nearest = hit.distance;
            }
            System.Array.Clear(objectHits, 0, count);
            return result;
        }
    }
}
