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
        public Vector3 linearVelocity, angularVelocity;
    }

    // What a stretched paw holds. Surfaces and partners only anchor the paw; props take its pull.
    public enum ArmGrip { None, Surface, Crew, Prop }

    [Serializable]
    public struct ArmState
    {
        public float extend; // 0 = folded and hidden, 1 = fully stretched.
        public ArmGrip grip;
        // Crew: partner index + 1. Prop: prop id. 0: the hand is in world space.
        public int target;
        // World point of the paw, or a point in the target's frame (position and rotation, no scale).
        public Vector3 hand;
        // Outward normal of the gripped surface, in the same frame as hand. Zero for an open paw.
        public Vector3 normal;
    }

    [Serializable]
    public sealed class CrewMember
    {
        public const int CoatCount = 6, MaxHealth = 100;
        public string id, name;
        public int index, color, held, emote = -1, hp = MaxHealth, lastInput;
        public Vector3 position, velocity;
        public float height = 1.55f, crouchHold;
        public float carryElapsed, biteProtection, noiseTravel, ragdollStillTime;
        public bool participated;
        public string[] quickSlots = new string[Hotbar.Size];
        public int selectedSlot, coins;
        public long coinRevision;
        [NonSerialized] internal float waterTime;
        [NonSerialized] internal bool noclip, godmode;
        internal bool DamageImmune => dev && (noclip || godmode);

        internal void SetCoins(int balance)
        {
            if (balance < 0 || balance == coins) return;
            coins = balance;
            if (coinRevision < long.MaxValue) coinRevision++;
            Expedition.I?.SaveLocalWallet(this);
        }

        internal void ImportCoins(int balance, long revision)
        {
            if (balance < 0 || revision <= coinRevision) return;
            coins = balance;
            coinRevision = revision;
        }
        public int shopReceipt;
        public ShopResult shopResult;
        public float clubRecovery;
        public float yaw, pitch, stamina = 4f, flash, hurt, emoteTime;
        public bool crouched, grounded, sprinting, dev, exhausted;
        public CrewReaction reaction;
        public RagdollBodyPose recoveryPose;
        public RagdollJointPose[] ragdollPose;
        public Vector3 hitDirection, reactionDirection, knockback;
        public float reactionTime, reactionDuration;
        public bool fallForward;
        public ArmState leftArm, rightArm;
        // An active floor checkpoint schedules the next return here.
        public bool rebirthPaid;
        public Vector3 rebirthPoint;
        public float rebirthYaw, rebirthIn;
        public bool CanAct => hp > 0 && reaction == CrewReaction.Normal;
        // Thrown off its feet: falling, lying as a ragdoll or getting up.
        public bool KnockedDown => hp > 0 && reaction is CrewReaction.Fall or CrewReaction.Ragdoll or CrewReaction.GetUp;

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        internal bool ValidEquipmentAndReaction()
        {
            if (coinRevision < 0 || !Hotbar.Valid(quickSlots, selectedSlot, coins) || held != 0 && selectedSlot != Hotbar.Hands ||
                shopReceipt < 0 || (int)shopResult is < 0 or > (int)ShopResult.InventoryFull ||
                !Finite(clubRecovery) || clubRecovery < 0 ||
                (int)reaction < 0 || (int)reaction > (int)CrewReaction.GetUp ||
                (int)recoveryPose < 0 || (int)recoveryPose > (int)RagdollBodyPose.SideDown ||
                !Finite(reactionTime) || !Finite(reactionDuration) || !Finite(ragdollStillTime) ||
                !Finite(hitDirection) || !Finite(reactionDirection) || !Finite(knockback) ||
                !Finite(rebirthPoint) || !Finite(rebirthYaw) || !Finite(rebirthIn) || rebirthIn < 0) return false;
            if (ragdollPose == null) return true;
            if (ragdollPose.Length > 32) return false;
            foreach (var joint in ragdollPose)
            {
                var q = joint.rotation;
                if (!Finite(joint.position) || !Finite(joint.linearVelocity) || !Finite(joint.angularVelocity) ||
                    !Finite(q.x) || !Finite(q.y) || !Finite(q.z) || !Finite(q.w)) return false;
            }
            return true;
        }

        internal void ResetReaction()
        {
            reaction = CrewReaction.Normal;
            recoveryPose = default;
            reactionTime = reactionDuration = ragdollStillTime = 0;
            hitDirection = reactionDirection = knockback = Vector3.zero;
            ragdollPose = null;
            fallForward = false;
        }
    }

    [Serializable]
    public struct PilotInput
    {
        public int sequence, colorSelection, quickSlot, sceneEpoch, hostEpoch, shopOrder;
        public Vector2 move;
        public float yaw, pitch;
        public bool sprint, crouch, jump, interact, drop, useItem;
        public bool reachLeft, reachRight; // Held paw buttons: the matching arm stretches while pressed.
        // Running total of the mouse strokes, in degrees, made while a paw holds a door leaf: forward is positive.
        // It wraps at DoorRules.DragWrap. The host turns the leaf by the stroke since the previous input.
        public float doorDrag;
        public int emote; // 0 = none, 1..4 select a pose.
        public float toss; // 0 = none, otherwise the throw charge in (0, 1] when the throw key was released.
        public float voice; // Microphone loudness in [0, 1] while the radio key keeps it on; enemies hear it.
        public int voiceCommand; // VoiceCommand recognized from the player's speech, 0 = none.
        [NonSerialized] internal int flyVertical; // Read only for the host's own noclip controls.
        public readonly bool HasAction => jump || drop || interact || emote != 0 || colorSelection != 0 || quickSlot != 0 ||
            toss > 0 || voiceCommand != 0 || useItem || shopOrder != 0;
    }

    // Anything a cat can drop or throw. The host simulates loose items with rigid bodies and
    // publishes their pose; guests only display it.
    [Serializable]
    public class PhysicalItem
    {
        public Vector3 position, velocity, spin, safeFloor;
        public bool hasSafeFloor;
        public Quaternion rotation = Quaternion.identity;
        public bool loose;  // false: resting in its cradle or carried; true: a physics body owns the pose.
        public int toss;    // Incremented by the host when it places the body again (drop, throw, reset).
        public int thud;    // Incremented by the host when the body strikes something hard enough to be heard.

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        internal bool ValidMotion() => Finite(safeFloor) && Finite(position) && Finite(velocity) && Finite(spin) &&
            Finite(rotation.x) && Finite(rotation.y) && Finite(rotation.z) && Finite(rotation.w);
    }

    [Serializable]
    public sealed class Relic : PhysicalItem
    {
        public int id; // 1..5 fragments, 6 assembled key.
        public int bellPulse;
        public string owner = "";
        public bool active;
    }

    // A host-simulated physics prop, such as a crate.
    [Serializable]
    public sealed class PropState
    {
        public int id;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public int warp; // Incremented by the host when the prop jumps, for example back to its start: guests snap.
    }

    // A loose item that is not an artifact. Items in a
    // quick slot are not loot; they return to the world when a cat drops or throws them.
    [Serializable]
    public sealed class Loot : PhysicalItem
    {
        public int id;           // Unique on the current floor.
        public string kind = ""; // LootKinds.*
        public string tag = "";  // Soul: the crew ID it belongs to.
    }

    // The pose of a door leaf that an enemy broke off its hinges. The host simulates it as a loose body.
    [Serializable]
    public sealed class DoorDebris
    {
        public int index;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
    }

    [Serializable]
    public sealed class RatScoutState
    {
        public string witness, contact;
        public Vector3 sighting;
        public float stunned, yaw, speed;
        public int patrol;

        internal void CopyFrom(RatScoutState source)
        {
            witness = source.witness;
            contact = source.contact;
            sighting = source.sighting;
            stunned = source.stunned;
            yaw = source.yaw;
            speed = source.speed;
            patrol = source.patrol;
        }

        internal bool Valid() => (witness?.Length ?? 0) <= 128 && (contact?.Length ?? 0) <= 128 &&
            float.IsFinite(sighting.x) && float.IsFinite(sighting.y) && float.IsFinite(sighting.z) &&
            float.IsFinite(yaw) && stunned >= 0f && stunned <= ActorTuning.ClubStun && speed >= 0f && speed <= 2f &&
            patrol is >= -1 and <= 1024;
    }

    [Serializable]
    public sealed class WatcherState
    {
        public int id;
        public EnemyKind kind;
        public Vector3 position;
        public float yaw, pursuitRetry, stunRemaining, revealIn;
        public string mode, markedPlayer;
        public bool disguised;
        public Vector3[] ratPositions = Array.Empty<Vector3>();
        public RatScoutState[] ratScouts = Array.Empty<RatScoutState>();
        public Vector3 ratReportPoint;
        public bool ratReportPending;
        public float moveAnimation;
        public bool deployed, struck, inspectedCover, forcefulStrike;
        public string victim;
        public Vector3 clue, destination, lastProgress;
        public Vector3[] corners = Array.Empty<Vector3>(), rememberedCover = Array.Empty<Vector3>();
        public int corner, node;
        public float pause, remainingSearch, strikeTime, pathRefresh, progressTime, spawnRetry, checkKeyAfter;
        public string[] noticed = Array.Empty<string>();
        public float[] attention = Array.Empty<float>();
        public int[] visited = Array.Empty<int>();
        public float[] visitAges = Array.Empty<float>();

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 point) => Finite(point.x) && Finite(point.y) && Finite(point.z);

        internal bool Valid()
        {
            return Finite(position) && Finite(yaw) && Finite(pursuitRetry) && Finite(stunRemaining) && stunRemaining >= 0 &&
                (revealIn >= 0 && revealIn <= .5f && (revealIn == 0 || kind == EnemyKind.Mimic && deployed && !disguised)) &&
                (markedPlayer == null || markedPlayer.Length <= 128) &&
                (ratPositions == null || ratPositions.Length <= 3 && Array.TrueForAll(ratPositions, Finite)) &&
                (ratScouts == null || ratScouts.Length == 0 || kind == EnemyKind.RatKing && deployed &&
                    ratScouts.Length == RatSwarm.Count && Array.TrueForAll(ratScouts, rat => rat != null && rat.Valid())) &&
                Finite(ratReportPoint) && (!ratReportPending || kind == EnemyKind.RatKing && deployed) &&
                moveAnimation >= 0f && moveAnimation <= 2f &&
                noticed != null && attention != null && noticed.Length == attention.Length &&
                Array.TrueForAll(noticed, id => !string.IsNullOrEmpty(id)) &&
                Array.TrueForAll(attention, value => value >= 0 && value <= 1) &&
                visited != null && visitAges != null && visited.Length == visitAges.Length &&
                Array.TrueForAll(visitAges, age => Finite(age) && age >= 0) &&
                corners != null && rememberedCover != null && corner >= 0 &&
                Array.TrueForAll(corners, Finite) && Array.TrueForAll(rememberedCover, Finite) &&
                Finite(clue) && Finite(destination) && Finite(lastProgress) &&
                Finite(pause) && Finite(remainingSearch) && Finite(strikeTime) && Finite(pathRefresh) &&
                Finite(progressTime) && Finite(spawnRetry) && Finite(checkKeyAfter);
        }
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
        public bool finale;
        public WatcherState watcher;
        public WatcherState[] watchers = Array.Empty<WatcherState>();
        public bool finalArtifactTaken;
        public FloorCutscenePhase cutscenePhase;
        public string cutsceneWitness = "";
        public float cutsceneTime;
        public string[] cutsceneReturning = Array.Empty<string>(), cutsceneVotes = Array.Empty<string>();
        public bool cutsceneSkipped;
        public int keyChests, openDoors, reversedDoors;
        // Door leaves by FloorDoor.index: the angle as a share of the authored open turn, signed by the side it is open
        // to, and the doors broken off their hinges with the poses of their leaves. openDoors and reversedDoors follow
        // the angles.
        public float[] doorAngles = Array.Empty<float>();
        public int brokenDoors;
        public DoorDebris[] doorDebris = Array.Empty<DoorDebris>();
        // Key chests with the lid up and keys already put into the gate, by chest index. See KeyRules.
        public int keyChestsOpen, gateKeys;
        public bool gateOpen;
        public int voiceSwitches; // VoiceSwitch.index bits flipped from their starting state by spoken commands.
        // The altar ritual of the fifth floor, see RitualRules: its stage, the word shown over the altar, the words
        // named in a row, the words shown since the row began, and counters of judged answers and of mistakes.
        public int ritual, ritualWord, ritualCount, ritualShown, ritualPulse, ritualMisses;
        public int openedChests, mimicChestIndex = -1;
        public int keyChestMask, claimedChestGear;
        public ChestGear[] chestGear = Array.Empty<ChestGear>();
        public bool chestGearFound;
        public float defeatRemaining = -1f;
        // The tally of the run under way and the report of the last finished one, see RunTally.
        public RunTally tally = new RunTally();
        public RunReport report = new RunReport();
        public string[] elevatorVisitors = Array.Empty<string>();
        public bool exitOpen, transitioning, test, runPrepared;
        public bool incubatorActive;
        public Vector3 incubatorPoint;
        public float incubatorYaw;
        public CrewMember[] crew = Array.Empty<CrewMember>();
        public Relic[] items = Array.Empty<Relic>();
        public PropState[] props = Array.Empty<PropState>();
        // On/off state of every plate, lever and door of the map, by mechanism id - 1.
        public bool[] switches = Array.Empty<bool>();
        // Extra state of a part beyond on/off, such as the heading of a weather vane, by mechanism id - 1.
        public int[] values = Array.Empty<int>();
        public Loot[] loot = Array.Empty<Loot>();
        public int nextLoot;
        public Vector3 enemyPosition;
        public float enemyYaw;
        public string enemyMode = "";
        public CrewMember Find(string id) => Array.Find(crew, person => person.id == id);

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static bool Finite(Quaternion q) => Finite(q.x) && Finite(q.y) && Finite(q.z) && Finite(q.w);

        internal bool MigrationDataValid()
        {
            if (crew == null || absent == null || Array.Exists(crew, actor => actor == null || !actor.ValidEquipmentAndReaction()) ||
                Array.Exists(absent, actor => actor == null || !actor.ValidEquipmentAndReaction()) ||
                !Finite(defeatRemaining) || tally?.Valid() != true || report?.Valid() != true || !Finite(incubatorPoint) || !Finite(incubatorYaw) ||
                incubatorActive && phase != "Dungeon") return false;
            if (watcher != null && !watcher.Valid() || !EncounterRules.Valid(this) || !ChestRules.Valid(this) || !RitualRules.Valid(this) ||
                winners == null || winners.Length > 6) return false;
            if (!FloorCutscene.Valid(this) || items == null || Array.Exists(items, item => item == null || !item.ValidMotion()))
                return false;
            if (elevatorVisitors == null || elevatorVisitors.Length > 256 ||
                Array.Exists(elevatorVisitors, id => string.IsNullOrEmpty(id) || id.Length > 128)) return false;
            if (switches == null || switches.Length > 1024 || values == null || values.Length > 1024) return false;
            if (doorAngles == null || doorAngles.Length > FloorDoor.MaxDoors ||
                Array.Exists(doorAngles, value => float.IsNaN(value) || value < -1.01f || value > 1.01f)) return false;
            if (doorDebris == null || doorDebris.Length > FloorDoor.MaxDoors || Array.Exists(doorDebris, debris => debris == null ||
                debris.index is < 0 or >= FloorDoor.MaxDoors || !Finite(debris.position) || !Finite(debris.rotation))) return false;
            if (loot == null || loot.Length > LootKinds.MaxLoose || nextLoot < 0) return false;
            var lootIds = new System.Collections.Generic.HashSet<int>();
            foreach (var entry in loot)
                if (entry == null || !lootIds.Add(entry.id) || entry.id <= 0 || entry.id > nextLoot || !entry.ValidMotion() ||
                    !LootKinds.Known(entry.kind) || entry.tag == null || entry.tag.Length > 128) return false;
            if (winners.Length != 0 && (!Guid.TryParseExact(lastWinId, "N", out _) ||
                lastWinDifficulty < 1 || lastWinDifficulty == int.MaxValue)) return false;
            if (slot == 0 && phase != "Dungeon") return true;
            if (slot is < 0 or > 3 || slot == 0 && !test || !Guid.TryParseExact(runId, "N", out _)) return false;
            if (phase != "Dungeon") return true;
            return entry != null && entry.Valid() && entry.runId == runId && entry.difficulty == difficulty &&
                (phase != "Dungeon" || entry.floor == floor);
        }
    }

    // Append only: scenes and prefabs store these as numbers.
    public enum StationKind { Slots, Shop, Color, Part, Socket, HandIn, Exit, Key, Chest, Incubator, Loot, KeyChest, Door, Gate, Departure, Vane, FinalLever }

    public static class GameIdentity
    {
        public const string Name = "MeowDeep";
        public static bool IsPrereleaseTag(string tag) => tag != null &&
            System.Text.RegularExpressions.Regex.IsMatch(tag, @"\Aprerelease-[1-9][0-9]*\z");
        public static readonly string[] Floors = { "Лобби", "Служебный ход", "Библиотека", "Алхимические залы", "Затопленные стоки", "Казармы" };
    }
}
