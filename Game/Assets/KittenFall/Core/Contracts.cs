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
        public float yaw, pitch, stamina = 4f, flash, hurt, emoteTime, carryElapsed, biteProtection, noiseTravel;
        public bool participated;
        public bool crouched, grounded, sprinting, dev, exhausted, directionalHit;
    }

    [Serializable]
    public struct PilotInput
    {
        public int sequence, colorSelection, sceneEpoch, hostEpoch;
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
    public sealed class WatcherState
    {
        public bool deployed, struck, inspectedCover;
        public string victim;
        public Vector3 clue, destination, lastProgress;
        public Vector3[] corners = Array.Empty<Vector3>(), rememberedCover = Array.Empty<Vector3>();
        public int corner, node;
        public float pause, remainingSearch, strikeTime, pathRefresh, progressTime, spawnRetry, checkKeyAfter;
        public string[] noticed = Array.Empty<string>();
        public float[] attention = Array.Empty<float>();
        public int[] visited = Array.Empty<int>();
        public float[] visitAges = Array.Empty<float>();
    }

    [Serializable]
    public sealed class WorldState
    {
        public string scene = "Intro", phase = "Intro";
        public int snapshot, hostEpoch = 1, sceneEpoch, floor, slot, difficulty = 1, delivered, sockets, fusedParts, victory;
        public string runId = "", lastWinId = "";
        public int lastWinDifficulty;
        public string[] winners = Array.Empty<string>();
        public CrewMember[] absent = Array.Empty<CrewMember>();
        public RunCheckpoint entry;
        public bool resumeSelected, finale;
        public WatcherState watcher;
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
