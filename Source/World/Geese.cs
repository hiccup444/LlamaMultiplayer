using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class Geese
    {
        readonly Session session;
        internal Geese(Session session) { this.session = session; }

        const int calm = 0, chasingUs = 1, gone = 2;
        const int maxGooseIndex = 4096;
        const float chaseTimeoutSeconds = 1.5f;

        sealed class Chase
        {
            internal string who;
            internal float heard, sent;
            internal AnimalTrail trail;
        }

        readonly Dictionary<int, Chase> chases = new Dictionary<int, Chase>();
        readonly HashSet<int> onUs = new HashSet<int>();
        readonly HashSet<int> awake = new HashSet<int>(); // tell the others if it disappears after the chase
        readonly Dictionary<global::Log, int> indices = new Dictionary<global::Log, int>();
        readonly Dictionary<string, HashSet<int>> goneByFloor = new Dictionary<string, HashSet<int>>();
        readonly HashSet<int> missing = new HashSet<int>();
        Spawner flock;

        internal bool ChasedByOther(global::Log goose) =>
            session.InParty && indices.TryGetValue(goose, out int index) &&
            chases.TryGetValue(index, out var chase) && session.Now - chase.heard < chaseTimeoutSeconds;

        internal void SendMissing(string who, string floor)
        {
            if (goneByFloor.TryGetValue(floor, out var gone))
                session.Tell(who, new Parcel { op = "geese", area = floor, data = Wire.Json(gone) });
        }

        internal void EndRun() => goneByFloor.Clear();

        internal void LeaveFloor()
        {
            chases.Clear();
            onUs.Clear();
            awake.Clear();
            missing.Clear();
            indices.Clear();
            flock = null;
        }

        internal void Share()
        {
            if (!session.InParty) return;
            if (!flock) flock = SceneLookup.One<Spawner>();
            if (!flock) return;
            bool watching = false;
            foreach (var player in session.people)
                if (player.Key != session.Me && player.Value.area == session.area)
                {
                    watching = true;
                    break;
                }

            for (int i = 0; i < flock.spawnedMonsters.Count; i++)
            {
                var go = flock.spawnedMonsters[i];
                if (!go || !go.TryGetComponent(out global::Log goose)) continue;
                indices[goose] = i;
                if (missing.Contains(i))
                {
                    // hiding the goose mid-dialogue leaves the box open
                    if (go.activeSelf && !global::Log.SequenceActive) go.SetActive(false);
                    continue;
                }
                bool mine = go.activeInHierarchy && goose.IsFollowing() && !ChasedByOther(goose);
                if (mine)
                {
                    onUs.Add(i);
                    awake.Add(i);
                    if (watching) SendGoose(i, chasingUs, go.transform.position, reliable: false);
                }
                else if (!go.activeInHierarchy)
                {
                    onUs.Remove(i);
                    if (awake.Remove(i)) SendGoose(i, gone, go.transform.position);
                }
                else if (onUs.Remove(i)) SendGoose(i, calm, go.transform.position);
            }
        }

        void SendGoose(int index, int state, Vector2 at, bool reliable = true) =>
            session.AskHost(new Parcel { op = "goose", area = session.area, count = index, pose = state, x = at.x, y = at.y, time = session.Now }, reliable);

        [FromGuest("goose", limited: false)]
        void Goose(string who, Parcel m)
        {
            if (m.area == null || session.people[who].area != m.area || !m.area.StartsWith("Forest#group.")) return;
            if (!Areas.ValidPoint(m.x, m.y)) return;
            if (m.count < 0 || m.count > maxGooseIndex) return;
            if (m.pose == gone)
            {
                if (!goneByFloor.TryGetValue(m.area, out var away)) goneByFloor[m.area] = away = new HashSet<int>();
                away.Add(m.count);
            }
            var news = new Parcel { op = "goose", area = m.area, key = who, count = m.count, pose = m.pose, x = m.x, y = m.y, time = m.time };
            session.Broadcast(news, who, m.pose != chasingUs, m.area);
            if (who != session.Me) GooseMoved(news);
        }

        [FromHost("goose")]
        void GooseMoved(Parcel m)
        {
            if (m.area != session.area || m.key == session.Me) return;
            if (m.pose == gone) missing.Add(m.count);
            if (!flock || m.count < 0 || m.count >= flock.spawnedMonsters.Count) return;
            var go = flock.spawnedMonsters[m.count];
            if (!go || !go.TryGetComponent(out global::Log goose)) return;
            if (m.pose == gone)
            {
                chases.Remove(m.count);
                awake.Remove(m.count);
                if (!global::Log.SequenceActive) go.SetActive(false);
                return;
            }
            if (missing.Contains(m.count) || !(m.time >= 0 && m.time < float.MaxValue)) return;
            chases.TryGetValue(m.count, out var chase);
            bool continuing = chase != null && chase.who == m.key && session.Now - chase.heard < chaseTimeoutSeconds;
            if (continuing && m.time < chase.sent) return;
            // lower player ID wins if we both woke it up
            if (onUs.Contains(m.count) && string.CompareOrdinal(session.Me, m.key) < 0) return;
            onUs.Remove(m.count);
            if (goose.IsFollowing()) goose.FollowStop();
            if (m.pose == calm)
            {
                chases.Remove(m.count);
                go.transform.position = new Vector3(m.x, m.y, go.transform.position.z);
                return;
            }
            if (!continuing)
                chases[m.count] = chase = new Chase { who = m.key };
            chase.heard = session.Now;
            chase.sent = m.time;
            chase.trail.Add(new Vector2(m.x, m.y), m.time, chase.heard, true);
        }

        [FromHost("geese", needsFarm: true)]
        void GeeseLeft(Parcel m)
        {
            if (m.area == session.area) missing.UnionWith(Wire.Read<int[]>(m.data));
        }

        internal void Move()
        {
            if (chases.Count == 0 || !flock || !session.hero || Time.deltaTime <= 0) return;
            var screen = View.Here(session.hero.transform.position);
            foreach (var pair in chases)
            {
                var go = pair.Key < flock.spawnedMonsters.Count ? flock.spawnedMonsters[pair.Key] : null;
                if (!go || !go.TryGetComponent(out global::Log goose) || session.Now - pair.Value.heard >= chaseTimeoutSeconds) continue;
                Vector2 from = go.transform.position;
                var next = pair.Value.trail.Next(from, screen, session.Now, Time.deltaTime);
                if (next == from) continue;
                go.transform.position = new Vector3(next.x, next.y, go.transform.position.z);
                goose.changeAnim(next - from);
            }
        }
    }

    [HarmonyPatch(typeof(global::Log), "CheckDistance")]
    static class GooseBusy
    {
        static bool Prefix(global::Log __instance, Animator ___anim)
        {
            if (Plugin.Current?.geese.ChasedByOther(__instance) != true) return true;
            if (___anim) ___anim.SetBool("wakeUp", true);
            return false;
        }
    }

    [HarmonyPatch(typeof(global::Log), "OnTriggerEnter2D")]
    static class GooseBump
    {
        static bool Prefix(global::Log __instance) => Plugin.Current?.geese.ChasedByOther(__instance) != true;
    }
}
