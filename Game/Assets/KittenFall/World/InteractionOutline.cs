using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeowDeep
{
    [DefaultExecutionOrder(250)]
    internal sealed class InteractionOutline : MonoBehaviour
    {
        static readonly int Centre = Shader.PropertyToID("_MeshCentre");

        Material mask, material;
        Transform outlined;
        readonly List<MeshRenderer> copies = new List<MeshRenderer>();
        int used;

        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnlyInPlayerCamera;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnlyInPlayerCamera;
            Clear();
        }

        void LateUpdate()
        {
            var camera = ActorStage.PlayerCamera;
            var game = Expedition.I;
            var target = camera && camera.isActiveAndEnabled && game && WorldMap.Current &&
                WorldMap.Current.gameObject.scene.name == game.State.scene && !game.State.transitioning &&
                RadioLink.CanAdvance && !GameScreen.BlocksInput && !ActorStage.DirectorActive
                ? Target(game) : null;
            if (target == outlined && (target || used == 0)) return;
            Clear();
            outlined = target;
            if (!target) return;
            if (!material) CreateMaterials();
            foreach (var surface in target.GetComponentsInChildren<MeshRenderer>())
            {
                if (!surface.enabled || !surface.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                Copy(surface, filter.sharedMesh, mask);
                Copy(surface, filter.sharedMesh, material);
            }
        }

        void Copy(MeshRenderer source, Mesh mesh, Material pass)
        {
            if (used == copies.Count) copies.Add(null);
            var copy = copies[used];
            if (!copy)
            {
                var node = new GameObject("Interaction outline") { hideFlags = HideFlags.DontSave };
                node.AddComponent<MeshFilter>();
                copies[used] = copy = node.AddComponent<MeshRenderer>();
                copy.shadowCastingMode = ShadowCastingMode.Off;
                copy.receiveShadows = false;
                copy.lightProbeUsage = LightProbeUsage.Off;
                copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
                copy.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            used++;
            copy.transform.SetParent(source.transform, false);
            copy.gameObject.layer = source.gameObject.layer;
            copy.GetComponent<MeshFilter>().sharedMesh = mesh;
            var materials = new Material[mesh.subMeshCount];
            Array.Fill(materials, pass);
            copy.sharedMaterials = materials;
            var properties = new MaterialPropertyBlock();
            properties.SetVector(Centre, mesh.bounds.center);
            copy.SetPropertyBlock(properties);
            copy.enabled = true;
        }

        void OnlyInPlayerCamera(ScriptableRenderContext _, Camera camera)
        {
            bool hidden = camera != ActorStage.PlayerCamera;
            for (int i = 0; i < used; i++)
                if (copies[i]) copies[i].forceRenderingOff = hidden;
        }

        void Clear()
        {
            for (int i = 0; i < used; i++)
            {
                var copy = copies[i];
                if (!copy) continue;
                copy.enabled = false;
                copy.transform.SetParent(transform, false);
            }
            used = 0;
            outlined = null;
        }

        void CreateMaterials()
        {
            var shader = Resources.Load<Shader>("MeowDeep/InteractionOutline");
            // Write the visible silhouette first, then draw only the expanded edge outside it.
            mask = new Material(shader) { renderQueue = (int)RenderQueue.Transparent + 5 };
            mask.SetFloat("_Width", 0f);
            mask.SetInt("_ColorMask", 0);
            mask.SetInt("_StencilTest", (int)CompareFunction.Always);
            mask.SetInt("_StencilPass", (int)StencilOp.Replace);
            material = new Material(shader) { renderQueue = mask.renderQueue + 1 };
        }

        static Transform Target(Expedition game)
        {
            var actor = game.State.Find(game.LocalId);
            if (actor?.CanAct != true) return null;
            var aim = ActorStage.LocalAim(actor);
            var station = CrewMotion.Aim(actor, aim.Forward);
            if (station && CanUse(game, actor, station)) return Visual(station);

            if (actor.held != 0 || LootKinds.InPaws(actor) != null) return null;
            var arms = ActorStage.Body(actor)?.Arms;
            if (!arms) return null;
            var settings = arms.Settings;
            // Use the same full-reach probes as the paws, including their shoulder offsets and wall checks.
            for (int i = 0; i < 2; i++)
            {
                if (!ArmRules.Probe(aim, i == 0, settings, 1f, out _, out var hit)) continue;
                var door = ReachArms.DoorLeaf(hit.collider);
                if (door && !door.Broken) return door.leaf.transform;
                var body = hit.collider.attachedRigidbody;
                if (body && actor.stamina >= ActorTuning.CarryMinStamina &&
                    body.TryGetComponent<PhysicsProp>(out var prop)) return prop.transform;
            }
            return null;
        }

        static bool CanUse(Expedition game, CrewMember actor, Station station)
        {
            var state = game.State;
            int index = station.index;
            return station.kind switch
            {
                StationKind.Shop => game.ShopsOpen,
                StationKind.Color => state.phase == "Lobby",
                StationKind.Slots => state.phase == "Lobby" && game.IsHost,
                StationKind.Departure => state.phase == "Lobby" && game.IsHost && game.HasPreparedRun,
                StationKind.Loot => Hotbar.FreeSlot(actor) != 0 && Array.Exists(state.loot, item => item.id == index),
                StationKind.Chest => !ChestRules.Opened(state, index) || Hotbar.FreeSlot(actor) != 0 &&
                    (KeyRules.KeyShown(state, ChestRules.KeyAt(state, index), true) || ChestRules.AvailableGear(state, index) != null),
                StationKind.Part or StationKind.Key => actor.held == 0,
                StationKind.Gate => state.phase == VoiceRoom.Phase || !state.gateOpen &&
                    (KeyRules.Unlocked(state) || KeyRules.Carried(actor) > 0),
                StationKind.Socket => state.floor == 5 && actor.held is >= 1 and <= 5 &&
                    (state.sockets & (1 << index)) == 0 && (state.fusedParts & (1 << (actor.held - 1))) == 0,
                StationKind.FinalLever => state.floor == 5 && !state.exitOpen,
                StationKind.HandIn => !state.exitOpen && KeyRules.Unlocked(state) && FinalReceiver.Allows(station, state) &&
                    (state.floor == 5 ? actor.held == 6 && state.sockets == 31 : actor.held == state.floor && state.floor > 0),
                StationKind.Incubator => CanUseIncubator(game, actor, station),
                _ => false
            };
        }

        static bool CanUseIncubator(Expedition game, CrewMember actor, Station station)
        {
            var incubator = station.GetComponentInParent<Incubator>();
            if (!incubator || actor.coins < incubator.Price) return false;
            return game.IsSolo ? !actor.rebirthPaid : game.SoulInPaws(actor) is { hp: <= 0 };
        }

        static Transform Visual(Station station)
        {
            if (station.TryGetComponent<FloorDoor>(out var door) && door.leaf) return door.leaf.transform;
            var lobbyMesh = station.kind switch
            {
                StationKind.Shop => "SM_Shop",
                StationKind.Slots => "SM_Workshop",
                StationKind.Color => "SM_Wardrobe",
                _ => null
            };
            if (lobbyMesh != null && station.transform.parent && station.transform.parent.parent)
            {
                var visual = station.transform.parent.parent.Find("Geometry/" + lobbyMesh);
                if (visual) return visual;
            }
            return station.transform;
        }

        void OnDestroy()
        {
            foreach (var copy in copies)
                if (copy) Destroy(copy.gameObject);
            if (mask) Destroy(mask);
            if (material) Destroy(material);
        }
    }
}
