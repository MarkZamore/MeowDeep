using System;
using UnityEngine;

namespace MeowDeep
{
    public enum CrewReaction { Normal, Hit, Fall, Ragdoll, GetUp }
    public enum RagdollBodyPose { FaceUp, FaceDown, SideUp, SideDown }

    [Serializable]
    public struct RagdollJointPose
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    [Serializable]
    public sealed class CrewMember
    {
        public string id, name;
        public int index, color, held, emote = -1, hp = 100, lastInput;
        public Vector3 position, velocity;
        public float height = 1.55f, crouchHold;
        public float yaw, pitch, stamina = 4f, flash, hurt, emoteTime;
        public bool crouched, grounded, sprinting, dev, exhausted;
        public CrewReaction reaction;
        public RagdollBodyPose recoveryPose;
        public RagdollJointPose[] ragdollPose;
        public Vector3 hitDirection, reactionDirection, knockback;
        public float reactionTime, reactionDuration;
        public bool fallForward;
        public bool CanAct => hp > 0 && reaction == CrewReaction.Normal;

        internal void ResetReaction()
        {
            reaction = CrewReaction.Normal;
            recoveryPose = default;
            reactionTime = reactionDuration = 0;
            hitDirection = reactionDirection = knockback = Vector3.zero;
            ragdollPose = null;
            fallForward = false;
        }
    }

    [Serializable]
    public struct PilotInput
    {
        public int sequence, colorSelection, sceneEpoch;
        public Vector2 move;
        public float yaw, pitch;
        public bool sprint, crouch, jump, interact, drop;
        public bool leaveWardrobe; // The fur colour panel closed: step off the wardrobe tile.
        public int emote; // 0 = none, 1..4 select a pose.
    }

    [Serializable]
    public sealed class Relic
    {
        public int id; // 1..5 fragments, 6 assembled key.
        public int bellPulse;
        public string owner = "";
        public Vector3 position;
        public bool active;
    }

    [Serializable]
    public sealed class WorldState
    {
        public string scene = "Intro", phase = "Intro";
        public int snapshot, sceneEpoch, floor, slot, difficulty = 1, delivered, sockets, victory;
        public bool exitOpen, transitioning, test;
        public CrewMember[] crew = Array.Empty<CrewMember>();
        public Relic[] items = Array.Empty<Relic>();
        public Vector3 enemyPosition;
        public float enemyYaw;
        public string enemyMode = "";
        public CrewMember Find(string id) => Array.Find(crew, person => person.id == id);
    }

    public enum StationKind { Slots, Shop, Color, Part, Socket, HandIn, Exit, Key }

    public static class GameIdentity
    {
        public const string Name = "MeowDeep";
        public static readonly string[] Floors = { "Лобби", "Служебный ход", "Библиотека", "Алхимические залы", "Затопленные стоки", "Казармы", "Полигон" };
    }
}
