using System;
using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    // The next step usually arrives before we finish drawing this one.
    internal sealed class FarmerWalk
    {
        const double delay = .1;
        const double coast = .15;
        const float jump = 3, maxSpeed = 12;
        const float minStride = .01f; // a still player can drift by a fraction of a pixel

        internal struct Step
        {
            internal double time;
            internal Vector2 feet;
            internal int direction, pose;
            internal bool walking, wet;

            internal Step(Member person)
            {
                time = person.step / 1000d;
                feet = new Vector2(person.x, person.y);
                direction = person.direction;
                pose = person.pose;
                walking = person.moving;
                wet = person.wet;
            }
        }

        readonly List<Step> steps = new List<Step>(16);
        Step last, shown;
        double offset, lastLag, jitter, played, drawn;
        Vector2 correction;
        int visit, number;

        internal void Start(Member person, double now)
        {
            visit = person.visit;
            number = person.number;
            last = shown = new Step(person);
            offset = lastLag = now - last.time;
            jitter = 0;
            played = last.time - delay;
            drawn = now;
            correction = Vector2.zero;
            steps.Clear();
            steps.Add(last);
        }

        internal void Add(Member person, double now)
        {
            if (steps.Count == 0 || person.visit != visit || person.number != number)
            {
                Start(person, now);
                return;
            }
            var step = new Step(person);
            if (step.time <= last.time) return;

            var distance = step.feet - last.feet;
            if (distance.sqrMagnitude > jump * jump || Street.Contains(step.feet) != Street.Contains(last.feet))
            {
                Start(person, now);
                return;
            }

            double lag = now - step.time;
            double gap = step.time - last.time;
            // Leave a little more room on a choppy connection.
            jitter += (Math.Min(.08, Math.Abs(lag - lastLag)) - jitter) * .125;
            lastLag = lag;
            // A half-second between idle updates isn't a half-second stride.
            if (gap > .12 && !last.walking)
            {
                steps.Clear();
                double stride = Math.Min(delay, Math.Max(.065, distance.magnitude / 6));
                last.time = step.time - stride;
                steps.Add(last);
                offset = Math.Max(lag, Math.Min(offset, lag + .06));
                played = last.time - delay;
                correction = Vector2.zero;
            }
            else
            {
                // Two packets arriving together shouldn't change our walking speed.
                double drift = lag + jitter - offset;
                offset += Math.Max(-.001, Math.Min(.002, drift * .04));
            }

            if (steps.Count == steps.Capacity) steps.RemoveAt(0);
            steps.Add(step);
            if (last.walking && played > last.time)
                correction = shown.feet - At(played).feet;
            last = step;
        }

        Step At(double time)
        {
            var from = steps[0];
            if (time <= from.time) return from;
            for (int i = 1; i < steps.Count; i++)
            {
                var to = steps[i];
                if (time < to.time)
                {
                    var frame = to.walking ? to : from;
                    float t = (float)((time - from.time) / (to.time - from.time));
                    frame.feet = Vector2.Lerp(from.feet, to.feet, t);
                    frame.walking = (to.feet - from.feet).sqrMagnitude >= minStride * minStride &&
                        frame.pose != (int)PlayerState.sit && frame.pose != (int)PlayerState.attack;
                    return frame;
                }
                from = to;
            }

            // Missed a step. Carry on briefly, then wait for the next one.
            double late = time - from.time;
            if (from.walking && steps.Count > 1)
            {
                var previous = steps[steps.Count - 2];
                var speed = (from.feet - previous.feet) / (float)(from.time - previous.time);
                double ahead = Math.Min(late, previous.walking ? coast : .05);
                from.feet += Vector2.ClampMagnitude(speed, maxSpeed) * (float)ahead;
            }
            if (late > coast + .1) from.walking = false;
            return from;
        }

        internal Step Draw(Member person, double now)
        {
            // A roster can get here ahead of the movement packet.
            Add(person, now);
            double time = now - offset - delay;
            // Keep the last pair in case the next packet is late.
            int finished = 0;
            while (finished + 2 < steps.Count && steps[finished + 1].time <= time) finished++;
            if (finished > 0) steps.RemoveRange(0, finished);
            var frame = At(time);
            float elapsed = (float)(now - drawn);
            if (correction != Vector2.zero)
            {
                float ease = correction.magnitude * (1 - Mathf.Exp(-elapsed / .075f));
                correction = Vector2.MoveTowards(correction, Vector2.zero, Mathf.Min(ease, 3 * elapsed));
                if (correction.sqrMagnitude < .000001f) correction = Vector2.zero;
                frame.feet += correction;
            }

            played = time;
            drawn = now;
            shown = frame;
            return frame;
        }
    }
}
