using System;
using System.Collections.Generic;
using System.Linq;
using Pathfinding;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class WaitPoint
    {
        public int id;
        public float x,y;
        public bool stopped;
        public Direction? facing;

        internal static Direction Facing(GenericCharacter c)
        {
            if(!c.TryGetComponent(out Animator anim))return 0;
            return DirectionExtension.ToDirection(new Vector2(anim.GetFloat("X"),anim.GetFloat("Y")));
        }
    }

    [HarmonyPatch(typeof(CharacterManager),"SettledAtDoor")]
    static class Arrived
    {
        // The door stall check can't see another player's conversation.
        static bool Prefix(GenericCharacter script,out bool __state)
        {
            __state=script is Children && Plugin.Current?.WaitingForChat(script)==true;
            return !__state;
        }

        static void Postfix(GenericCharacter script,bool __state)
        {
            if(__state || !script || !script.info || Plugin.Current==null)return;
            Plugin.Current.Settled(script.info.id);
            if(Plugin.Current.homes!=null)StreetCrossing.Arrived(script);
        }
    }

    internal sealed partial class Session
    {
        sealed class Walk
        {
            internal AIPath path;
            internal Vector2 last,target;
            internal float moved;
            internal bool underway;
            internal int seen;

            internal bool Stopped(Vector2 here,float now,bool paused)
            {
                Vector2 dest=path.destination;
                // A player can stop someone at the door before they take their first step.
                if(paused && Areas.ValidPoint(dest.x,dest.y) && (dest-here).sqrMagnitude>.25f)
                {
                    moved=now;
                    last=here;
                    target=dest;
                    underway=false;
                    return true;
                }
                // Some routes finish a fraction of a tile from their marker.
                float close=path.isActiveAndEnabled && path.canMove && !path.isStopped ? .5f : .15f;
                if ((path.isActiveAndEnabled && path.reachedEndOfPath) || !Areas.ValidPoint(dest.x, dest.y) ||
                    (dest-here).sqrMagnitude<close*close || (target-dest).sqrMagnitude>.04f)
                {
                    last=here;
                    target=dest;
                    moved=now;
                    underway=false;
                    return false;
                }
                if((here-last).sqrMagnitude>.0025f)
                {
                    moved=now;
                    last=here;
                    underway=true;
                }
                // A step can stop even when the pathfinder still wants to move.
                return (underway || path.isActiveAndEnabled && path.hasPath) && now-moved>=.55f;
            }
        }

        readonly Dictionary<int,Walk> walks=new Dictionary<int,Walk>();
        readonly Dictionary<int,WaitPoint> waitingOnRoute=new Dictionary<int,WaitPoint>();
        readonly List<WaitPoint> delays=new List<WaitPoint>();
        float renewWait;
        int sample;

        // A blocked destination can still count as an arrival in vanilla.
        internal void Settled(int id)
        {
            if(walks.TryGetValue(id,out var walk))walk.underway=false;
        }

        void ResetWalks()
        {
            walks.Clear();
            waitingOnRoute.Clear();
            renewWait=0;
        }

        void CheckRoutes()
        {
            if(!local.manager || local.manager.ActorsPending)return;
            delays.Clear();
            sample++;
            bool dirty=false;
            foreach(var row in local.characters)
            {
                var c=row.Value;
                if(!c || !c.isActiveAndEnabled || !c.info || c.info is ChildrenInfo || c.info.m.follow ||
                   c.awaitingSuccessor || local.hidden.Contains(c) ||
                   routes.Stop(row.Key,out var hold) && (!hold.walking || hold.area!=area))continue;
                if(!walks.TryGetValue(row.Key,out var walk) || !walk.path || walk.path.gameObject!=c.gameObject)
                {
                    if(!c.TryGetComponent(out AIPath path))continue;
                    walks[row.Key]=walk=new Walk{path=path};
                }
                Vector2 here=c.transform.position;
                if(walk.seen!=sample-1 || walk.seen==0)
                {
                    walk.underway=false;
                    walk.moved=Now;
                    walk.last=here;
                }
                walk.seen=sample;
                bool paused=c.stop && !c.onStairs && (c.playerInRange || c.ApproachPaused);
                bool stopped=walk.Stopped(here,Now,paused);
                if(!stopped && string.IsNullOrEmpty(c.departingTo))continue;
                Direction? facing=paused && stopped ? WaitPoint.Facing(c) : (Direction?)null;
                if(!waitingOnRoute.TryGetValue(row.Key,out var before) || before.stopped!=stopped || before.facing!=facing)
                    dirty=true;
                delays.Add(new WaitPoint{id=row.Key,x=here.x,y=here.y,stopped=stopped,facing=facing});
            }
            if(!dirty && waitingOnRoute.Count==delays.Count && (delays.Count==0 || Now<renewWait))return;
            waitingOnRoute.Clear();
            foreach(var p in delays)waitingOnRoute[p.id]=p;
            renewWait=Now+2;
            AskHost(new Parcel{op="wait",area=area,epoch=epoch,data=Wire.Json(delays)});
        }

        [FromGuest("wait")]
        void Waits(string who,Parcel m)
        {
            if(people[who].area!=m.area || !rooms.Owns(m.area,who,m.epoch) ||
                m.data==null || m.data.Length>12000)return;
            var points=Wire.Read<List<WaitPoint>>(m.data);
            if (points == null || points.Count > 100 ||
                points.Any(p => p == null || !native.Known(p.id) || !Areas.ValidPoint(p.x, p.y))) return;
            if(routes.Waiting(who,m.area,points,native.Clock))
                Broadcast(new Parcel{op="routes",data=routes.Snapshot()});
        }
    }
}
