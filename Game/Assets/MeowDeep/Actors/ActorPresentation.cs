using UnityEngine;

namespace MeowDeep
{
    internal struct ActorPose
    {
        internal Vector3 feet;
        internal float yaw, pitch, height;
        internal Vector3 Eye => feet + Vector3.up * ActorTuning.EyeHeight(height);
        internal Vector3 Face(float heading) => Eye + Quaternion.Euler(0, heading, 0) * Vector3.forward * ActorTuning.FaceDistance(height);

        internal static ActorPose Of(CrewMember actor) => new ActorPose
        {
            feet = actor.position, yaw = actor.yaw, pitch = actor.pitch,
            height = actor.height
        };

        internal static ActorPose Between(ActorPose from, ActorPose to, float t) => new ActorPose
        {
            feet = Vector3.Lerp(from.feet, to.feet, t),
            yaw = Mathf.LerpAngle(from.yaw, to.yaw, t),
            pitch = Mathf.Lerp(from.pitch, to.pitch, t),
            height = Mathf.Lerp(from.height, to.height, t)
        };
    }

    // Render between fixed steps locally and between confirmed poses for a remote crew member.
    // CharacterController, interaction and prediction always use the full simulation step.
    internal sealed class ActorPresentation
    {
        const float TeleportDistance = 1.5f;
        const float DefaultInterval = 1f / 15;
        ActorPose previous, target;
        CrewMember snapshot;
        Vector3 correction;
        bool fixedStep;
        double receivedAt;
        float interval = DefaultInterval;

        internal void Reset()
        {
            fixedStep = false;
            snapshot = null;
            correction = Vector3.zero;
            interval = DefaultInterval;
        }

        internal void BeforeStep(CrewMember actor)
        {
            previous = ActorPose.Of(actor);
            fixedStep = true;
            snapshot = null;
        }

        // The controller has already reconciled. Fade the difference from the last predicted feet.
        internal void Reconcile(Vector3 difference)
        {
            correction = difference.sqrMagnitude >= TeleportDistance * TeleportDistance ? Vector3.zero :
                Vector3.ClampMagnitude(correction + difference, .35f);
        }

        internal ActorPose Local(CrewMember actor)
        {
            var current = ActorPose.Of(actor);
            if (!fixedStep || (current.feet - previous.feet).sqrMagnitude >= TeleportDistance * TeleportDistance)
            {
                Reset();
                return current;
            }
            float fraction = (float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime);
            var pose = ActorPose.Between(previous, current, fraction);
            correction *= Mathf.Exp(-Time.deltaTime / .065f);
            pose.feet += correction;
            return pose;
        }

        internal ActorPose Remote(CrewMember actor)
        {
            double now = Time.timeAsDouble;
            if (!ReferenceEquals(snapshot, actor))
            {
                var current = ActorPose.Of(actor);
                float elapsed = (float)(now - receivedAt);
                if (snapshot == null || elapsed > .35f ||
                    (target.feet - current.feet).sqrMagnitude >= TeleportDistance * TeleportDistance)
                {
                    previous = current;
                    interval = DefaultInterval;
                }
                else
                {
                    previous = ActorPose.Between(previous, target, elapsed / interval);
                    interval = Mathf.Lerp(interval, Mathf.Clamp(elapsed, .025f, .12f), .25f);
                }
                target = current;
                snapshot = actor;
                fixedStep = false;
                receivedAt = now;
            }
            return ActorPose.Between(previous, target, (float)(now - receivedAt) / interval);
        }
    }
}
