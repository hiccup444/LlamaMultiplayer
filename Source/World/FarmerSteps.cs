using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class FarmerSteps
    {
        const float refreshSeconds = .5f;
        const float relaySeconds = .02f;
        const int repeatsAfterStop = 3;
        const float maxViewExtent = 128;
        const float barelyMoved = .003f, cameraMoved = .05f;

        readonly Session session;
        readonly Areas rooms;
        readonly List<Parcel> pending = new List<Parcel>();
        readonly List<Parcel> nearby = new List<Parcel>();

        int visit, repeats;
        readonly double started = Time.unscaledTimeAsDouble;
        long lastStamp;
        float sentAt, nextRelay;
        Vector2 stood;
        Parcel lastStep;

        internal FarmerSteps(Session session, Areas rooms)
        {
            this.session = session;
            this.rooms = rooms;
        }

        internal void Enter(string area)
        {
            visit = (visit + 1) % 256;
            Repeat();
            session.AskHost(new Parcel { op = "enter", area = area, seq = lastStamp, count = visit });
        }

        // The packet where someone stopped can get lost.
        internal void Repeat() => repeats = repeatsAfterStop;

        internal bool Stopped => lastStep?.walking == true && session.hero.MoveVector == Vector3.zero;

        internal void Send()
        {
            var hero = session.hero;
            Vector2 position = hero.transform.position;
            var farmer = session.people[session.Me];
            var step = new Parcel
            {
                op = "motion", area = session.area, visit = visit, person = farmer.number, key = session.Me,
                x = position.x, y = position.y, count = (int)hero.direction, pose = (int)hero.currentState,
                walking = hero.MoveVector != Vector3.zero && (position - stood).sqrMagnitude > barelyMoved * barelyMoved,
                wet = hero.playerIn == PlayerIn.Water
            };
            stood = position;
            if (hero.riddenAnimal)
            {
                step.mount = hero.riddenAnimal.animalTrait.id;
                step.count = (int)Rider.Facing(hero.riddenAnimal, hero.direction);
            }
            session.WriteLeads(step);
            if (session.simulation != session.Me)
            {
                var view = View.Here(position);
                step.cx = view.x;
                step.cy = view.y;
                step.width = view.w;
                step.height = view.h;
                step.nearby = session.local.Missing(view, session.Now);
            }

            if (Different(step, lastStep)) Repeat();
            else if (repeats > 0) repeats--;
            else if (step.tracks == null && step.nearby == null && session.Now - sentAt < refreshSeconds) return;

            sentAt = session.Now;
            lastStep = step;
            // Milliseconds since joining double as the step number.
            long stamp = (long)System.Math.Round((Time.unscaledTimeAsDouble - started) * 1000);
            step.seq = lastStamp = System.Math.Max(stamp, lastStamp + 1);
            if (!session.Hosting) Pose(farmer, step);
            session.AskHost(step, reliable: false);
        }

        internal static bool Different(Parcel a, Parcel b) => b == null || a.walking || a.walking != b.walking ||
            new Vector2(a.x - b.x, a.y - b.y).sqrMagnitude > barelyMoved * barelyMoved ||
            a.count != b.count || a.pose != b.pose || a.mount != b.mount || a.wet != b.wet ||
            a.visit != b.visit || a.width != b.width || a.height != b.height ||
            Mathf.Abs(a.cx - b.cx) > cameraMoved || Mathf.Abs(a.cy - b.cy) > cameraMoved;

        void Pose(Member member, Parcel msg)
        {
            if (msg.seq <= member.step) return;
            bool street = member.OnGreen;
            member.spot = null;
            member.step = msg.seq;
            if (msg.nearby != null) member.nearby = msg.nearby;
            if (Areas.ValidPoint(msg.cx, msg.cy) && msg.width > 0 && msg.width <= maxViewExtent &&
                msg.height > 0 && msg.height <= maxViewExtent)
                member.screen = new View { x = msg.cx, y = msg.cy, w = msg.width, h = msg.height };
            member.moving = msg.walking;
            member.x = msg.x;
            member.y = msg.y;
            member.direction = msg.count;
            if (street != member.OnGreen) session.rosterVersion++;
            member.pose = msg.pose;
            member.mount = msg.mount;
            member.wet = msg.wet;
            if (msg.key != session.Me && msg.area == session.area)
                session.avatars.Step(msg.key, member);
        }

        [FromHost("motion")]
        void FarmerMoved(Parcel m)
        {
            m.key = session.Numbered(m.person);
            if (m.key == null || m.key == session.Me) return;
            var peer = session.people[m.key];
            if (peer.visit != m.visit || m.seq <= peer.step) return;
            m.area = peer.area;
            Pose(peer, m);
            session.ReadLeads(m);
        }

        [FromGuest("motion", limited: false)]
        void Move(string who, Parcel msg)
        {
            var player = session.people[who];
            if (player.watching || player.area == null || player.visit != msg.visit || msg.seq <= player.step) return;
            if (!Areas.ValidPoint(msg.x, msg.y)) return;
            msg.key = who;
            msg.area = player.area;
            Pose(player, msg);
            session.whereabouts.Moved(who, msg);
            if (who != session.Me) session.ReadLeads(msg);
            pending.Add(msg);
        }

        bool CanWait()
        {
            if (session.people.Count <= 2 || session.Now >= nextRelay) return false;
            foreach (var step in pending)
            {
                if (!step.walking || step.tracks != null || step.nearby != null) return false;
                if (!rooms.Owns(step.area, session.Me)) return false;
            }
            return true;
        }

        internal void Share(bool flush = false)
        {
            if (pending.Count == 0) return;
            if (session.closed || session.disconnected)
            {
                pending.Clear();
                return;
            }
            if (!flush && CanWait()) return;

            nextRelay = session.Now + relaySeconds;
            foreach (var player in session.people)
            {
                if (player.Key == session.Me) continue;
                string area = player.Value.area;
                nearby.Clear();
                foreach (var step in pending)
                    if (step.area == area && step.key != player.Key) nearby.Add(step);

                if (nearby.Count == 0) continue;
                foreach (var packet in MotionWire.Packets(nearby, rooms.Owns(area, player.Key)))
                    session.Deliver(player.Key, packet, reliable: false);
            }
            nearby.Clear();
            pending.Clear();
        }
    }
}
