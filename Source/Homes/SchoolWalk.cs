using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    // Standing in the road brings up the prompt. It isn't a conversation yet.
    [HarmonyPatch(typeof(GenericCharacter),"OnPlayerFocus")]
    sealed class SchoolRun:MonoBehaviour
    {
        CharacterPath passing;
        float until;

        static void Prefix(GenericCharacter __instance)
        {
            if(!(__instance is Children kid) || !kid.info || kid.info.m.follow)return;
            var s=Plugin.Current;
            var leg=kid.info.m.selectedPath;
            if(s==null || !s.running || leg==null || leg.walkAround || kid.onStairs ||
                kid.awaitingSuccessor || !kid.TryGetComponent(out AIPath path))return;
            bool home=Homes.Parse(s.area)>=0 && Homes.Parse(leg.scene)>=0;
            if(!home && (s.area!="MainScene" || leg.scene!="MainScene"))return;
            // A second farmer can get the prompt while the first still has it.
            if(!s.WaitingForChat(kid) && (kid.stop || !path.isActiveAndEnabled || path.reachedEndOfPath))return;
            if(!kid.TryGetComponent(out SchoolRun walk))walk=kid.gameObject.AddComponent<SchoolRun>();
            walk.StartCoroutine(walk.WalkOn(s,kid,leg,home));
        }

        void OnDisable()=>passing=null;

        IEnumerator WalkOn(Session s,Children kid,CharacterPath leg,bool home)
        {
            // The same prompt can come back several times on the way past.
            if(passing!=leg || s.Unpaused>until+3)
            {
                passing=leg;
                // A parent standing at the front door can hold up the whole nursery.
                until=s.Unpaused+(home?0:s.simulation==s.Me?8:1.5f);
            }
            yield return null;
            while(s.running && (home || s.area=="MainScene") && kid.playerInRange && kid.stop &&
                kid.info && !kid.info.m.follow && kid.info.m.selectedPath==leg)
            {
                if(s.Unpaused>=until && !s.paused && !kid.conversation && !kid.onStairs &&
                    !kid.awaitingSuccessor && !s.WaitingForChat(kid) && (!s.GameMenu || !s.GameMenu.open))
                {
                    until=s.Unpaused;
                    kid.SetWakeUpTrue(false);
                    yield break;
                }
                yield return null;
            }
        }
    }

    internal sealed partial class Session
    {
        // A child can stop for a chat with the farmer running this area.
        readonly Dictionary<GenericCharacter,(float until,CharacterPath leg,bool roaming)> waitingKids=
            new Dictionary<GenericCharacter,(float,CharacterPath,bool)>();
        readonly List<GenericCharacter> leavingKids=new List<GenericCharacter>();
        float nextKidCheck;

        internal bool WaitingForChat(GenericCharacter c)=>
            c && c.stop && c.info && waitingKids.TryGetValue(c,out var wait) && wait.leg==c.info.m.selectedPath && wait.until>Unpaused;

        void LetKidsGo(bool all=false)
        {
            if(waitingKids.Count==0 || !all && Now<nextKidCheck)return;
            nextKidCheck=Now+.5f;
            foreach(var c in waitingKids.Keys)
                if(all || !WaitingForChat(c))leavingKids.Add(c);
            foreach(var c in leavingKids)
            {
                var wait=waitingKids[c];
                waitingKids.Remove(c);
                if(!c || !c.isActiveAndEnabled || !c.stop || c.conversation || c.playerInRange || !c.info ||
                    c.info.m.follow || wait.leg==null || c.info.m.selectedPath!=wait.leg)continue;
                if(wait.roaming)c.curRandomMovementCoroutine=c.StartCoroutine(c.RandomMovement());
                else c.SetWakeUpTrue();
            }
            leavingKids.Clear();
        }

        // The game rolls a new spot after every short walk. Only the player running the area picks it.
        bool Wander(TownSpot p,GenericCharacter c,AIPath path,bool arrived,float gap)
        {
            if(!p.moving && gap<.04f)
            {
                if(path.enabled && arrived)return false;
                if(!c.stop)c.SetWakeUpFalse();
                if(c.curRandomMovementCoroutine!=null)
                {
                    c.StopCoroutine(c.curRandomMovementCoroutine);
                    c.curRandomMovementCoroutine=null;
                }
                waitingKids[c]=(Unpaused+8,c.info.m.selectedPath,true);
                return false;
            }

            // A lost packet can leave just the end of the walk. Walk there too.
            waitingKids.Remove(c);
            var dest=p.moving?new Vector2(p.toX,p.toY):new Vector2(p.x,p.y);
            if(!path.enabled || ((Vector2)path.destination-dest).sqrMagnitude>.01f)
            {
                path.destination=dest;
                c.SetWakeUpTrue(false);
                if(path.isActiveAndEnabled)path.SearchPath();
            }
            // Save the catch-up for late arrivals, not a few steps across the park.
            return p.moving && path.enabled && gap>64;
        }

        bool ChildStep(TownSpot p,GenericCharacter c,AIPath path,bool arrived,float gap)
        {
            if(c.awaitingSuccessor || p.leg!=TownSpot.Leg(c.info))return false;
            if(c.playerInRange)
            {
                if(waitingKids.TryGetValue(c,out var wait) && !wait.roaming && wait.leg==c.info.m.selectedPath)
                {
                    if(p.moving || arrived)waitingKids.Remove(c);
                    else waitingKids[c]=(Unpaused+8,wait.leg,false);
                }
                return false;
            }
            if(!path)return true;
            if(p.roaming && c.info.m.selectedPath?.walkAround==true)return Wander(p,c,path,arrived,gap);
            if(p.moving && ((Vector2)path.destination-new Vector2(p.toX,p.toY)).sqrMagnitude>.1f)return false;

            // A short walk might finish between updates. Someone already through the door stops sending.
            if(p.moving || arrived)
            {
                if(waitingKids.Remove(c) && !path.enabled)c.SetWakeUpTrue(false);
                // A small position correction can skip the turn around a bed.
                if(gap<64 && Homes.Parse(area)>=0 && c.transform.position.y>9 &&
                    !c.stop && path.isActiveAndEnabled && !path.reachedEndOfPath)return false;
            }
            else if(waitingKids.ContainsKey(c) || path.isActiveAndEnabled && !c.stop)
                waitingKids[c]=(Unpaused+8,c.info.m.selectedPath,false); // Allow a missed update and a little lag.
            return !p.moving || path.enabled;
        }
    }
}
