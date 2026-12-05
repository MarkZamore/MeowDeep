using System.Collections.Generic;
using Meowdeep.LevelAssets;
using UnityEngine;

namespace MeowDeep
{
    // A dungeon door or gate swings both ways round its hinge as a
    // body with an angle and a spin: it keeps its momentum, slows down by friction, bounces off its stops and latches
    // shut when it comes slowly to the frame. It never turns into a cat or an enemy standing in its way.
    // A cat turns the leaf with a paw or by walking into it, an enemy shoves it out of its path, a spoken word
    // swings it open or shut. An enemy at a shut door with a cat close behind it may break the door instead: the leaf
    // flies off its hinges as a loose rigid body, knocks down any cat it strikes and shakes the view of everyone near.
    // The host simulates every leaf and sends its angle, or the pose of a broken leaf, in the snapshot. Guests draw it.
    public sealed class FloorDoor : MonoBehaviour, IVoiceTarget
    {
        public const int MaxDoors = 32;
        public const int GateDoorIndex = MaxDoors - 1;
        const float OpenShare = .06f, Skin = .02f, FlightTime = 3f;

        public LocationMotion motion;
        public Collider leaf;
        public bool gate;
        public int index;

        static readonly List<FloorDoor> live = new List<FloorDoor>();
        static readonly Collider[] touching = new Collider[24];
        readonly HashSet<string> struck = new HashSet<string>();
        readonly List<Collider> passing = new List<Collider>();

        DoorRules.Leaf shape;
        Vector3 hinge, closedCentre;
        Bounds doorway, navigationOpening;
        Rigidbody body;
        bool measured;
        Collider[] gateParts;
        UnityEngine.AI.NavMeshObstacle gateBlocker, storyBlocker;

        internal static FloorDoor KeyGate(WorldMap map) => map && map.floor is >= 1 and <= 5
            ? System.Array.Find(map.GetComponentsInChildren<FloorDoor>(), door => door.gate) : null;

        bool Movable(WorldState state) => !gate || state?.phase == "Dungeon" && KeyRules.Unlocked(state);
        internal bool Grabbable(Collider part) => measured && !StoryLock && !broken &&
            (gate ? IsLeaf(part) : leaf == part) && Movable(Expedition.I?.State);

        internal bool StoryLock => name == BarracksFinale.RedDoor && gameObject.scene.name == "Floor5";

        internal static FloorDoor BarracksDoor(UnityEngine.SceneManagement.Scene scene)
        {
            if (scene.name != "Floor5") return null;
            foreach (var door in live)
                if (door && door.gameObject.scene == scene && door.StoryLock) return door;
            return null;
        }

        // The angle and spin the host simulates, and the angle a guest draws.
        float angle, spin, shown, posed = float.NaN;
        float pawSpin, bodySpin, voiceGoal = float.NaN, voiceUntil, rollAfter, brokeAt;
        int paws;
        bool broken, primed;
        readonly SpeedLoop creak = new SpeedLoop("door-creak", ActorTuning.DoorCreakQuiet, ActorTuning.DoorCreakLoud,
            ActorTuning.DoorCreakGain, ActorTuning.DoorCreakLowPitch, ActorTuning.DoorCreakHighPitch);
        float creakAngle = float.NaN;

        int Bit => 1 << index;
        public bool Broken => broken;
        public float Angle => angle;
        public Vector3 Forward => shape.across;

        void Awake()
        {
            if (!motion || !leaf) return;
            doorway = leaf.bounds;
            closedCentre = doorway.center;
            navigationOpening = doorway;
            if (gate || StoryLock)
            {
                foreach (var part in motion.GetComponentsInChildren<Collider>())
                    if (part.enabled && !part.isTrigger) navigationOpening.Encapsulate(part.bounds);
            }
            if (gate)
            {
                index = GateDoorIndex;
                doorway = navigationOpening;
                closedCentre = doorway.center;
                gateParts = motion.GetComponentsInChildren<Collider>();
                gateBlocker = motion.GetComponentInChildren<UnityEngine.AI.NavMeshObstacle>();
            }
            if (StoryLock)
            {
                var blocker = new GameObject("Barracks closed passage");
                blocker.transform.SetParent(transform.parent, false);
                blocker.transform.SetPositionAndRotation(navigationOpening.center, Quaternion.identity);
                var scale = blocker.transform.lossyScale;
                storyBlocker = blocker.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                storyBlocker.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
                storyBlocker.size = new Vector3(Mathf.Max(.22f, navigationOpening.size.x) / Mathf.Abs(scale.x),
                    navigationOpening.size.y / Mathf.Abs(scale.y), navigationOpening.size.z / Mathf.Abs(scale.z));
                storyBlocker.carving = true;
                storyBlocker.carveOnlyStationary = false;
            }
            hinge = motion.transform.position;
            Quaternion delta = motion.openLocalRotation * Quaternion.Inverse(motion.closedLocalRotation);
            if (motion.transform.parent)
            {
                Quaternion frame = motion.transform.parent.rotation;
                delta = frame * delta * Quaternion.Inverse(frame);
            }
            delta.ToAngleAxis(out float turn, out var axis);
            if (turn > 180f)
            {
                turn = 360f - turn;
                axis = -axis;
            }
            if (gate || StoryLock || turn < 1f || !float.IsFinite(axis.x))
            {
                turn = 90f;
                axis = Vector3.up;
            }
            if (gate)
            {
                // The artist's origin is at one of the jambs. Keep that side on the vertical hinge.
                var along = doorway.size.x >= doorway.size.z ? Vector3.right : Vector3.forward;
                float side = Vector3.Dot(hinge - doorway.center, along) < 0f ? -1f : 1f;
                hinge = doorway.center + along * (side * (Vector3.Dot(doorway.extents, along) - Skin));
            }
            shape = DoorRules.Measure(Corners(), hinge, axis, turn);
            // The leaf moves as a kinematic body, so it shoves loose props aside instead of passing through them.
            body = motion.GetComponent<Rigidbody>();
            if (!body) body = motion.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            measured = true;
        }

        Vector3[] Corners()
        {
            var corners = new Vector3[8];
            int i = 0;
            if (!gate && leaf is BoxCollider box)
            {
                var half = box.size * .5f;
                for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                        for (int z = -1; z <= 1; z += 2)
                            corners[i++] = box.transform.TransformPoint(box.center + Vector3.Scale(half, new Vector3(x, y, z)));
                return corners;
            }
            var bounds = gate ? doorway : leaf.bounds;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                        corners[i++] = new Vector3(x == 0 ? bounds.min.x : bounds.max.x, y == 0 ? bounds.min.y : bounds.max.y,
                            z == 0 ? bounds.min.z : bounds.max.z);
            return corners;
        }

        void OnEnable()
        {
            live.Add(this);
            VoiceTargets.Add(this);
        }

        void OnDisable()
        {
            if (storyBlocker) storyBlocker.enabled = false;
            live.Remove(this);
            VoiceTargets.Remove(this);
        }

        // The door whose leaf a paw at `point` holds, if any.
        internal static FloorDoor LeafAt(Vector3 point)
        {
            foreach (var door in live)
            {
                if (!door.Grabbable(door.leaf)) continue;
                if (!door.gate && NearPart(door.leaf, point)) return door;
                if (door.gate)
                    foreach (var part in door.gateParts)
                        if (NearPart(part, point)) return door;
            }
            return null;
        }

        static bool NearPart(Collider part, Vector3 point) => part && part.enabled && !part.isTrigger &&
            (part.ClosestPoint(point) - point).sqrMagnitude < .15f * .15f;

        bool Touches(Vector3 feet, float radius) =>
            doorway.SqrDistance(feet + Vector3.up * .5f) < radius * radius;

        // A cat, an enemy or a loose body stands in the doorway, so the leaf cannot shut.
        // A paw reaching through the doorway does not count: it is the paw that closes the leaf.
        bool Occupied(WorldState state)
        {
            foreach (var actor in state.crew)
                if (actor.hp > 0 && Touches(actor.position, .45f)) return true;
            foreach (var enemy in state.watchers)
                if (enemy.deployed && Touches(enemy.position, .65f)) return true;
            return LooseBodyInDoorway();
        }

        bool LooseBodyInDoorway()
        {
            int count = Physics.OverlapBoxNonAlloc(doorway.center, doorway.extents, touching, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = touching[i];
                var other = collider.attachedRigidbody;
                // The leaves of neighbouring doors and other authored moving parts are not loose bodies.
                if (other && !other.GetComponent<LocationMotion>() && !collider.transform.IsChildOf(transform) &&
                    !ReachArms.IsArm(collider) && (!motion || !collider.transform.IsChildOf(motion.transform))) return true;
            }
            return false;
        }

        public Vector3 VoicePoint => doorway.center;
        internal Bounds NavigationOpening => navigationOpening;
        internal bool NavigationOpen => broken || Mathf.Abs(angle) >= .55f;

        static float Stored(WorldState state, int index) =>
            state.doorAngles != null && index < state.doorAngles.Length ? state.doorAngles[index] : 0f;

        bool BrokenIn(WorldState state) => (state.brokenDoors & Bit) != 0;

        // Doors answer "открой" and "закрой". The gate answers only after the keys have unlocked it.
        public bool Accepts(WorldState state, VoiceCommand command)
        {
            if (StoryLock) return false;
            if (!Movable(state) || BrokenIn(state)) return false;
            command = SwingCommand(command);
            float open = Mathf.Abs(Stored(state, index));
            return command == VoiceCommand.Open && open < .5f || command == VoiceCommand.Close && open > OpenShare && !Occupied(state);
        }

        // A spoken word swings the leaf: open away from the speaker, or shut.
        public void Obey(WorldState state, VoiceCommand command, CrewMember speaker)
        {
            if (!Accepts(state, command)) return;
            voiceGoal = SwingCommand(command) == VoiceCommand.Open ? AwayFrom(speaker != null ? speaker.position : doorway.center) : 0f;
            voiceUntil = Time.time + 4f;
        }

        VoiceCommand SwingCommand(VoiceCommand command) => gate ? command switch
        {
            VoiceCommand.Raise => VoiceCommand.Open,
            VoiceCommand.Lower => VoiceCommand.Close,
            _ => command
        } : command;

        // The open side away from a point: a speaker on the forward side opens the leaf to the other side.
        int AwayFrom(Vector3 point) => Vector3.Dot(point - closedCentre, shape.across) > 0f ? -1 : 1;

        // Host, from ReachArms: a paw at `grip` of a cat at `from` strokes the mouse by `stroke` degrees this step.
        internal void Drive(Vector3 grip, Vector3 from, float stroke, float dt, Vector3 walk = default)
        {
            if (StoryLock || broken || !measured || !Movable(Expedition.I?.State)) return;
            var turn = DoorRules.Turn(shape, grip - hinge);
            float mouse = DoorRules.PawSpin(grip - from, turn, stroke, dt, shape.openAngle);
            float walking = turn.sqrMagnitude > .0001f ? Vector3.Dot(walk, turn) / turn.sqrMagnitude : 0f;
            float limit = ActorTuning.DoorPawSpeed / shape.openAngle;
            pawSpin += Mathf.Clamp(mouse + walking, -limit, limit);
            paws++;
        }

        // Host, from the player's controller contact. Unlike an enemy shove, this only builds a modest swing.
        internal void PushByCat(Vector3 point, Vector3 normal, Vector3 velocity, Vector3 from)
        {
            var state = Expedition.I?.State;
            if (StoryLock || broken || !measured || state == null || state.transitioning || !Movable(state)) return;
            float speed = DoorRules.BodyPushSpeed(velocity, normal) / shape.openAngle;
            if (speed <= Mathf.Abs(bodySpin)) return;
            int side = ShoveSide(point, velocity, from);
            if (Gives(state, side)) bodySpin = side * speed;
        }

        // Host, from WatcherBrain: an enemy walking into the leaf at `point` along `direction` shoves it out of its
        // way. The leaf only ever turns away from the enemy, so it never swings back into it. A shut door with a cat
        // close behind it is often broken instead. False when the leaf cannot give way.
        internal bool Shove(WatcherBrain enemy, Vector3 point, Vector3 direction)
        {
            var game = Expedition.I;
            if (StoryLock || broken || !measured || !game || !game.IsHost || !RadioLink.CanAdvance || game.State.transitioning) return false;
            var state = game.State;
            if (!Movable(state)) return false;
            int side = ShoveSide(point, direction, enemy.transform.position);
            if (Mathf.Abs(angle) < .2f && Time.time >= rollAfter && state.phase == "Dungeon" && CatBehind(state, enemy.transform.position))
            {
                rollAfter = Time.time + ActorTuning.DoorBreakRetry;
                if (Random.value < ActorTuning.DoorBreakChance)
                {
                    Break(state, Through(enemy.transform.position, direction));
                    return true;
                }
            }
            if (!Gives(state, side)) return false;
            float shove = ActorTuning.EnemyDoorSpeed / shape.openAngle;
            spin = side > 0 ? Mathf.Max(spin, shove) : Mathf.Min(spin, -shove);
            voiceGoal = float.NaN;
            return true;
        }

        // Whether a shove at `point` along `direction` by an enemy at `from` would turn the leaf, so it may walk into it.
        internal bool Yields(Vector3 point, Vector3 direction, Vector3 from)
        {
            var game = Expedition.I;
            if (StoryLock || broken || !measured || !game || !Movable(game.State)) return false;
            return Gives(game.State, ShoveSide(point, direction, from));
        }

        // The stride turns the leaf its way. A shove at the hinge or along the leaf still turns it away from the enemy,
        // so a leaf met edge-on never stops it.
        int ShoveSide(Vector3 point, Vector3 direction, Vector3 from)
        {
            int side = DoorRules.ShoveSide(point - hinge, direction, shape.axis);
            return side != 0 ? side : DoorRules.AwaySide(shape, hinge, from, angle);
        }

        // An enemy stands within `reach` of the doorway or of the leaf as it is turned now.
        internal bool Near(Vector3 feet, float reach) =>
            !StoryLock && measured && !broken && Movable(Expedition.I?.State) &&
            (Touches(feet, reach) || DoorRules.Depth(shape, hinge, feet, reach, angle) > 0f);

        // Host: an enemy's head at `centre` would cut deeper into the leaf as it is turned now after moving by `stride`.
        internal bool HeadMeets(Vector3 centre, Vector3 stride, float radius)
        {
            if (!measured || broken || centre.y > doorway.max.y + radius || centre.y < doorway.min.y - radius) return false;
            float after = DoorRules.Depth(shape, hinge, centre + stride, radius + Skin, angle);
            return after > 0f && after > DoorRules.Depth(shape, hinge, centre, radius + Skin, angle);
        }

        // The leaf as it is turned now cuts into a round body standing at `feet`.
        internal bool Overlaps(Vector3 feet, float radius) =>
            measured && !broken && DoorRules.Depth(shape, hinge, feet, radius, angle) > 0f;

        // The closest whole door of the scene within `reach` of an enemy's feet.
        internal static FloorDoor Nearest(UnityEngine.SceneManagement.Scene scene, Vector3 feet, float reach)
        {
            FloorDoor nearest = null;
            float best = float.PositiveInfinity;
            foreach (var door in live)
            {
                if (!door || door.gameObject.scene != scene || !door.Near(feet, reach)) continue;
                float distance = door.doorway.SqrDistance(feet + Vector3.up * .5f);
                if (distance < best)
                {
                    best = distance;
                    nearest = door;
                }
            }
            return nearest;
        }

        // Host, from WatcherBrain: an enemy stuck at the leaf gives it a last shove away from itself, then walks
        // through it until it has left the doorway (Pass).
        internal void SwingAwayFrom(Vector3 point)
        {
            var game = Expedition.I;
            if (StoryLock || broken || !measured || !game || !game.IsHost || !Movable(game.State)) return;
            float shove = ActorTuning.EnemyDoorSpeed / shape.openAngle;
            spin = DoorRules.AwaySide(shape, hinge, point, angle) * shove;
            voiceGoal = float.NaN;
        }

        // Lets an enemy's body pass through the leaf, or collide with it again. A broken leaf always lets enemies by.
        internal void Pass(Collider enemy, bool through)
        {
            if (StoryLock || through && !Movable(Expedition.I?.State) || !through && broken) return;
            LetThrough(enemy, through);
        }

        bool Gives(WorldState state, int side)
        {
            if (side > 0 ? angle >= .97f : angle <= -.97f) return false;
            return !Blocked(state, angle, Mathf.Clamp(angle + side * .05f, -1f, 1f));
        }

        // A cat close to the doorway on the far side from the enemy.
        bool CatBehind(WorldState state, Vector3 enemy)
        {
            float enemySide = Vector3.Dot(enemy - closedCentre, shape.across);
            foreach (var actor in state.crew)
            {
                if (actor.hp <= 0) continue;
                var offset = actor.position - closedCentre;
                if (ActorTuning.Horizontal(offset).sqrMagnitude > ActorTuning.DoorBreakRadius * ActorTuning.DoorBreakRadius) continue;
                if (Vector3.Dot(offset, shape.across) * enemySide < 0f) return true;
            }
            return false;
        }

        // Through the doorway, away from the enemy, a little along its own stride.
        Vector3 Through(Vector3 enemy, Vector3 direction)
        {
            var through = shape.across * (Vector3.Dot(enemy - closedCentre, shape.across) > 0f ? -1f : 1f);
            var stride = ActorTuning.Horizontal(direction).normalized;
            if (Vector3.Dot(stride, through) > 0f) through = (through * 2f + stride).normalized;
            return through;
        }

        // The leaf may not turn deeper into a cat or an enemy, and does not shut on a loose body in the doorway.
        bool Blocked(WorldState state, float from, float to)
        {
            if (state?.crew != null)
                foreach (var actor in state.crew)
                    if (actor.hp > 0 && actor.reaction != CrewReaction.Ragdoll &&
                        Strikes(actor.position, ActorTuning.CapsuleRadius + Skin, from, to)) return true;
            foreach (var enemy in WatcherBrain.All)
                if (enemy && enemy.Solid && enemy.gameObject.scene == gameObject.scene &&
                    (Strikes(enemy.transform.position, ActorTuning.EnemyRadius + Skin, from, to) ||
                     enemy.Head(out var head, out float radius) && Strikes(head, radius + Skin, from, to))) return true;
            return Mathf.Abs(to) < Mathf.Abs(from) && Mathf.Abs(to) < .3f && LooseBodyInDoorway();
        }

        bool Strikes(Vector3 feet, float radius, float from, float to) =>
            feet.y < doorway.max.y && feet.y > doorway.min.y - 1.5f && DoorRules.Strikes(shape, hinge, feet, radius, from, to);

        // Host: advance every door of the scene by one physics step, after the paws have stroked them.
        internal static void Simulate(WorldState state, UnityEngine.SceneManagement.Scene scene, float dt)
        {
            for (int i = live.Count - 1; i >= 0; i--)
                if (live[i] && live[i].gameObject.scene == scene) live[i].Step(state, dt);
        }

        internal void Step(WorldState state, float dt)
        {
            if (!measured || dt <= 0f || state == null || index < 0 || index >= MaxDoors) return;
            if (gateBlocker) gateBlocker.enabled = !Movable(state);
            if (!Movable(state)) return;
            primed = true;
            // The host moves the leaf in physics steps and draws it between them.
            if (body.interpolation != RigidbodyInterpolation.Interpolate) body.interpolation = RigidbodyInterpolation.Interpolate;
            if (StoryLock)
            {
                angle = Stored(state, index);
                float nextAngle = BarracksFinale.Armed(state) ? Mathf.MoveTowards(angle, 1f, dt / BarracksFinale.OpeningTime) : 0f;
                if (!Blocked(state, angle, nextAngle)) angle = nextAngle;
                if (angle != posed) Pose(angle, true);
                posed = angle;
                storyBlocker.enabled = angle < .999f;
                Publish(state);
                return;
            }
            if (!broken && BrokenIn(state)) Adopt(state);
            if (broken)
            {
                Fly(state);
                Publish(state);
                return;
            }
            NudgedByRats(state);
            bool driven = paws > 0 || bodySpin != 0f;
            if (paws > 0)
            {
                spin = DoorRules.Steer(spin, pawSpin / paws, paws, dt, shape.openAngle);
                voiceGoal = float.NaN;
            }
            else if (bodySpin != 0f)
            {
                spin = DoorRules.Coast(spin, dt, shape.openAngle);
                // A cat walking behind a leaf does not brake a stronger shove in the same direction.
                if (spin * Mathf.Sign(bodySpin) < Mathf.Abs(bodySpin))
                    spin = Mathf.MoveTowards(spin, bodySpin, ActorTuning.DoorBodyAcceleration / shape.openAngle * dt);
                voiceGoal = float.NaN;
            }
            else if (!float.IsNaN(voiceGoal))
            {
                driven = true;
                float speed = ActorTuning.DoorVoiceSpeed / shape.openAngle;
                spin = DoorRules.Steer(spin, Mathf.Clamp((voiceGoal - angle) * 5f, -speed, speed), 1, dt, shape.openAngle);
                if (Mathf.Abs(voiceGoal - angle) < .01f || Time.time > voiceUntil) voiceGoal = float.NaN;
            }
            else spin = DoorRules.Coast(spin, dt, shape.openAngle);
            paws = 0;
            pawSpin = 0f;
            bodySpin = 0f;
            float next = DoorRules.Advance(angle, ref spin, dt);
            if (next != angle && Blocked(state, angle, next))
            {
                next = angle;
                spin = driven ? 0f : -spin * .15f;
            }
            // The latch never snaps the leaf shut onto a cat, an enemy or a loose body in its way.
            if (!driven && Mathf.Abs(next) > 0f && DoorRules.Latches(next, spin, shape.openAngle) && !Blocked(state, next, 0f))
            {
                next = 0f;
                spin = 0f;
            }
            angle = next;
            if (angle != posed) Pose(angle, true);
            posed = angle;
            Publish(state);
        }

        // A rat of the swarm that runs into a shut leaf nudges it open away from itself.
        void NudgedByRats(WorldState state)
        {
            if (Mathf.Abs(angle) > .05f || Mathf.Abs(spin) > .05f) return;
            foreach (var enemy in state.watchers)
            {
                if (!enemy.deployed || enemy.disguised || enemy.ratPositions == null) continue;
                for (int i = 0; i < enemy.ratPositions.Length; i++)
                {
                    var rat = enemy.ratPositions[i];
                    if (enemy.ratScouts?.Length == enemy.ratPositions.Length && enemy.ratScouts[i].stunned > 0f) continue;
                    if (Touches(rat, .38f))
                    {
                        spin = AwayFrom(rat) * ActorTuning.RatDoorSpeed / shape.openAngle;
                        return;
                    }
                }
            }
        }

        void Publish(WorldState state)
        {
            if (state.doorAngles == null || state.doorAngles.Length <= index)
            {
                var grown = new float[index + 1];
                if (state.doorAngles != null) System.Array.Copy(state.doorAngles, grown, state.doorAngles.Length);
                state.doorAngles = grown;
            }
            state.doorAngles[index] = Mathf.Round(angle * 1000f) / 1000f;
            if (gate) state.gateOpen = NavigationOpen;
            if (broken || Mathf.Abs(angle) > OpenShare) state.openDoors |= Bit;
            else state.openDoors &= ~Bit;
            if (!broken && angle < 0f) state.reversedDoors |= Bit;
            else state.reversedDoors &= ~Bit;
            if (!broken) return;
            state.brokenDoors |= Bit;
            var debris = Debris(state, true);
            debris.position = body.position;
            debris.rotation = body.rotation;
        }

        DoorDebris Debris(WorldState state, bool create)
        {
            state.doorDebris ??= System.Array.Empty<DoorDebris>();
            foreach (var entry in state.doorDebris)
                if (entry != null && entry.index == index) return entry;
            if (!create) return null;
            var added = new DoorDebris { index = index, position = body.position, rotation = body.rotation };
            var grown = new DoorDebris[state.doorDebris.Length + 1];
            System.Array.Copy(state.doorDebris, grown, state.doorDebris.Length);
            grown[grown.Length - 1] = added;
            state.doorDebris = grown;
            return added;
        }

        void Pose(float turn, bool simulated)
        {
            var rotation = Quaternion.SlerpUnclamped(motion.closedLocalRotation, motion.openLocalRotation, turn);
            var position = Vector3.Lerp(motion.closedLocalPosition, motion.openLocalPosition, Mathf.Abs(turn));
            var parent = motion.transform.parent;
            if (gate)
            {
                var frame = parent ? parent.rotation : Quaternion.identity;
                var swing = Quaternion.AngleAxis(turn * shape.openAngle, Vector3.up);
                var origin = parent ? parent.TransformPoint(motion.closedLocalPosition) : motion.closedLocalPosition;
                var pivoted = hinge + swing * (origin - hinge);
                position = parent ? parent.InverseTransformPoint(pivoted) : pivoted;
                rotation = Quaternion.Inverse(frame) * swing * frame * motion.closedLocalRotation;
            }
            else if (StoryLock)
            {
                var axis = parent ? parent.InverseTransformDirection(Vector3.up) : Vector3.up;
                rotation = Quaternion.AngleAxis(turn * 90f, axis) * motion.closedLocalRotation;
                position = motion.closedLocalPosition;
            }
            if (simulated && body && body.isKinematic)
            {
                body.MovePosition(parent ? parent.TransformPoint(position) : position);
                body.MoveRotation(parent ? parent.rotation * rotation : rotation);
            }
            else motion.transform.SetLocalPositionAndRotation(position, rotation);
        }

        // The host breaks the door: the leaf leaves its hinges and flies through the doorway.
        void Break(WorldState state, Vector3 through)
        {
            Loosen();
            brokeAt = Time.time;
            struck.Clear();
            body.linearVelocity = through * ActorTuning.DoorBreakSpeed + Vector3.up * ActorTuning.DoorBreakLift;
            body.angularVelocity = Vector3.Cross(Vector3.up, through) * Random.Range(3f, 6f) + shape.axis * Random.Range(-2.5f, 2.5f);
            // The leaf starts inside its frame. Let it leave the frame before it collides with the walls round it.
            int count = Physics.OverlapBoxNonAlloc(doorway.center, doorway.extents + Vector3.one * .05f, touching,
                Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            passing.Clear();
            for (int i = 0; i < count; i++)
                if (!touching[i].attachedRigidbody && !(touching[i] is CharacterController) && !IsLeaf(touching[i]))
                {
                    LetThrough(touching[i]);
                    passing.Add(touching[i]);
                }
            Publish(state);
            Feedback();
            Expedition.I?.BroadcastSoon();
        }

        // Enemies pass through a broken leaf, so they never get stuck in the debris; cats still collide with it.
        internal static void PassBrokenLeaves(Collider enemy)
        {
            if (!enemy) return;
            foreach (var door in live)
                if (door.broken) door.LetThrough(enemy);
        }

        void LetEnemiesThrough()
        {
            foreach (var enemy in WatcherBrain.All)
                if (enemy) LetThrough(enemy.Body);
        }

        void LetThrough(Collider enemy, bool through = true)
        {
            if (!enemy || !motion) return;
            foreach (var part in motion.GetComponentsInChildren<Collider>())
                if (part != enemy) Physics.IgnoreCollision(part, enemy, through);
        }

        internal bool IsLeaf(Collider collider) => collider && motion && collider.transform.IsChildOf(motion.transform);

        void Loosen()
        {
            broken = true;
            LetEnemiesThrough();
            spin = 0f;
            voiceGoal = float.NaN;
            body.isKinematic = false;
            body.useGravity = true;
            body.mass = ActorTuning.DoorMass;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        // A host that takes over a floor finds the door already broken: the leaf lies where the snapshot left it.
        void Adopt(WorldState state)
        {
            var debris = Debris(state, false);
            Loosen();
            brokeAt = Time.time - FlightTime;
            if (debris == null) return;
            body.position = debris.position;
            body.rotation = debris.rotation;
            motion.transform.SetPositionAndRotation(debris.position, debris.rotation);
        }

        // Host: the flying leaf knocks down every cat it strikes once, as long as it still flies fast.
        void Fly(WorldState state)
        {
            if (body.isKinematic) Loosen();
            if (passing.Count > 0 && Time.time - brokeAt > .4f)
            {
                foreach (var wall in passing)
                    if (wall) LetThrough(wall, false);
                passing.Clear();
            }
            if (Time.time - brokeAt > FlightTime || state.phase != "Dungeon") return;
            var velocity = body.linearVelocity;
            if (velocity.sqrMagnitude < ActorTuning.DoorHitSpeed * ActorTuning.DoorHitSpeed) return;
            LeafBox(out var centre, out var half, out var rotation);
            int count = Physics.OverlapBoxNonAlloc(centre, half + Vector3.one * .12f, touching, rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!touching[i].TryGetComponent<ActorView>(out var view)) continue;
                var actor = state.Find(view.Id);
                if (actor == null || actor.hp <= 0 || actor.reaction == CrewReaction.Ragdoll || !struck.Add(actor.id)) continue;
                Expedition.I?.Damage(actor.id, ActorTuning.DoorHitDamage, velocity, ActorTuning.DoorHitForce);
            }
        }

        void LeafBox(out Vector3 centre, out Vector3 half, out Quaternion rotation)
        {
            if (!gate && leaf is BoxCollider box)
            {
                var t = box.transform;
                centre = t.TransformPoint(box.center);
                var scale = t.lossyScale;
                half = new Vector3(Mathf.Abs(box.size.x * scale.x), Mathf.Abs(box.size.y * scale.y), Mathf.Abs(box.size.z * scale.z)) * .5f;
                rotation = t.rotation;
                return;
            }
            var bounds = leaf.bounds;
            if (gate)
                foreach (var part in gateParts)
                    if (part && part.enabled && !part.isTrigger) bounds.Encapsulate(part.bounds);
            centre = bounds.center;
            half = bounds.extents;
            rotation = Quaternion.identity;
        }

        // Every machine: the crash of a breaking door shakes the view of the cats near it.
        void Feedback()
        {
            ActorStage.Shake(closedCentre, ActorTuning.DoorBreakShake);
            Soundscape.DoorBreak(closedCentre);
        }

        void Update()
        {
            var game = Expedition.I;
            if (!game || game.State.scene != gameObject.scene.name) return;
            var state = game.State;
            if (gateBlocker) gateBlocker.enabled = !Movable(state);
            if (!measured) return;
            if (game.IsHost && RadioLink.CanAdvance)
            {
                Creak(angle);
                return;
            }
            // Guests draw the leaf from the snapshot.
            if (body.interpolation != RigidbodyInterpolation.None) body.interpolation = RigidbodyInterpolation.None;
            posed = float.NaN;
            if (StoryLock)
            {
                angle = BarracksFinale.Armed(state) ? Stored(state, index) : 0f;
                shown = primed ? Mathf.Lerp(shown, angle, 1f - Mathf.Exp(-24f * Time.deltaTime)) : angle;
                if (Mathf.Abs(shown - angle) < .002f || FloorCutscene.Playing(state) || state.cutscenePhase == FloorCutscenePhase.Seen)
                    shown = angle;
                storyBlocker.enabled = shown < .999f;
                primed = true;
                Pose(shown, false);
                return;
            }
            if (BrokenIn(state))
            {
                if (!broken)
                {
                    broken = true;
                    body.isKinematic = true;
                    LetEnemiesThrough();
                    if (primed) Feedback();
                }
                var debris = Debris(state, false);
                if (debris != null)
                {
                    float blend = 1f - Mathf.Exp(-18f * Time.deltaTime);
                    motion.transform.SetPositionAndRotation(Vector3.Lerp(motion.transform.position, debris.position, blend),
                        Quaternion.Slerp(motion.transform.rotation, debris.rotation, blend));
                }
                primed = true;
                Creak(0f);
                return;
            }
            angle = Stored(state, index);
            spin = 0f;
            shown = primed ? Mathf.Lerp(shown, angle, 1f - Mathf.Exp(-18f * Time.deltaTime)) : angle;
            primed = true;
            Pose(shown, false);
            Creak(shown);
        }

        // Every machine: the hinge creaks while the leaf turns, a paw drags it, a body pushes it or it swings on by
        // itself. The faster it turns, the louder and higher the creak; a broken leaf has no hinge left to creak.
        void Creak(float drawn)
        {
            float dt = Time.deltaTime;
            float rate = broken || dt <= 0f || float.IsNaN(creakAngle) ? 0f : Mathf.Abs(drawn - creakAngle) * shape.openAngle / dt;
            creakAngle = drawn;
            creak.Drive(rate, motion.transform, leaf.bounds.center, dt);
        }
    }
}
