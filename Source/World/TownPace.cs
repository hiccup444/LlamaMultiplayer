using System.Collections.Generic;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    // A late report used to pull someone back a step every time we heard from town.
    internal sealed class TownPace
    {
        struct Change
        {
            internal GenericCharacter person;
            internal AIPath path;
            internal Vector3 destination;
            internal float extra, until;
        }

        readonly List<Change> walks = new List<Change>();

        internal void Clear() => walks.Clear();

        internal void Forget(GenericCharacter person)
        {
            for (int i = walks.Count - 1; i >= 0; i--)
                if (walks[i].person == person) walks.RemoveAt(i);
        }

        internal static float Adjustment(Vector2 offset, Vector2 velocity)
        {
            float speed = velocity.magnitude;
            if (speed < .1f) return 0;
            // Only change their pace along the path. Don't cut across a corner.
            float ahead = Vector2.Dot(offset, velocity / speed);
            return Mathf.Clamp(ahead / (.8f * speed), -.45f, .7f);
        }

        internal void Match(GenericCharacter person, AIPath path, Vector3 offset, float now)
        {
            var extra = Adjustment(offset, path.desiredVelocity);
            if (Mathf.Abs(extra) < .03f) return;
            walks.Add(new Change
            {
                person = person,
                path = path,
                destination = path.destination,
                extra = extra,
                until = now + .6f
            });
        }

        internal void Walk(float now)
        {
            for (int i = walks.Count - 1; i >= 0; i--)
            {
                var step = walks[i];
                var path = step.path;
                var c = step.person;
                if (now >= step.until || !c || !c.isActiveAndEnabled || c.onStairs || c.stop || c.conversation ||
                    !path || !path.isActiveAndEnabled || !path.canMove || path.reachedEndOfPath || path.destination != step.destination)
                {
                    walks.RemoveAt(i);
                    continue;
                }
                // Move adds to the next pathfinding step. The game still owns maxSpeed.
                var delta = path.desiredVelocity * (step.extra * Mathf.Min(Time.deltaTime, .05f));
                path.Move(new Vector3(delta.x, delta.y, 0));
            }
        }
    }
}
