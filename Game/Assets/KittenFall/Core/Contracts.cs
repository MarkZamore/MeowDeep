using System;
using UnityEngine;

namespace MeowDeep
{
    [Serializable]
    public sealed class CrewMember
    {
        public string id, name;
        public int index, color, held, emote = -1, hp = 100, lastInput;
        public Vector3 position, velocity;
        public float height = 1.55f, crouchHold;
        public float yaw, pitch, stamina = 4f, flash, hurt, emoteTime;
        public bool crouched, grounded, sprinting, dev, exhausted, directionalHit;
    }

    [Serializable]
    public struct PilotInput
    {
        public int sequence, colorSelection, sceneEpoch;
        public Vector2 move;
        public float yaw, pitch;
        public bool sprint, crouch, jump, interact, drop;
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
        public float countdown = -1f;
        public bool exitOpen, transitioning, test;
        public CrewMember[] crew = Array.Empty<CrewMember>();
        public Relic[] items = Array.Empty<Relic>();
        public Vector3 enemyPosition;
        public float enemyYaw;
        public string enemyMode = "";
        public CrewMember Find(string id) => Array.Find(crew, person => person.id == id);
    }

    public enum StationKind { Slots, Cube, Color, Part, Socket, HandIn, Exit, Key }

    public static class GameIdentity
    {
        public const string Name = "MeowDeep";
        public static readonly string[] Floors = { "Лобби", "Служебный ход", "Библиотека", "Алхимические залы", "Затопленные стоки", "Казармы", "Полигон" };
    }
}
