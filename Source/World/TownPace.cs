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
            internal float extra, until, moved, sliding;
            internal Vector2 last, reported, side;
        }

        readonly List<Change> walks = new List<Change>();
        readonly ContactPoint2D[] contacts = new ContactPoint2D[4];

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
                last = person.transform.position,
                reported = person.transform.position + offset,
                moved = now,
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
                var velocity = (Vector2)path.desiredVelocity;
                var change = velocity * step.extra;
                if (step.extra > 0) change = PassCorner(ref step, velocity, change, now);
                walks[i] = step;
                path.Move(change * Mathf.Min(Time.deltaTime, .05f));
            }
        }

        // Judy can catch the corner of a beach chair on just one PC.
        Vector2 PassCorner(ref Change step, Vector2 velocity, Vector2 change, float now)
        {
            var here = (Vector2)step.person.transform.position;
            if ((here - step.last).sqrMagnitude > .0025f)
            {
                step.last = here;
                step.moved = now;
            }
            if (now >= step.sliding)
            {
                if (now - step.moved < .15f || velocity.sqrMagnitude < .25f || !step.person.myRigidbody) return change;
                step.moved = now;
                int count = step.person.myRigidbody.GetContacts(contacts);
                for (int i = 0; i < count; i++)
                {
                    var normal = contacts[i].normal;
                    if (Vector2.Dot(velocity, normal) >= -.5f) continue;
                    step.side = Vector2.Perpendicular(normal);
                    step.sliding = now + .15f;
                    break;
                }
                if (now >= step.sliding) return change;
            }

            // Follow the edge towards the reported walk, then let the pathfinder take over.
            float left = Vector2.Dot(step.reported - here, step.side);
            if (Mathf.Abs(left) < .03f) return change;
            float speed = step.path.maxSpeed;
            return step.side * Mathf.Clamp(left * 15, -speed, speed) - velocity;
        }
    }
}
