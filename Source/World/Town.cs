using System.Collections.Generic;
using System.Linq;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class TownSpot : Spot
    {
        // Near the goal, let the walk finish locally. Stopping early skips the arrival animation.
        internal const float arriving=.5f;
        internal const float nearbySquared=8*8;
        internal const float roundedArrival=arriving+.02f;
        public float toX,toY;
        public bool moving,roaming;
        public byte leg;

        internal static byte Leg(CharacterInfo info)
        {
            // A trip to the door isn't part of the timetable.
            if(info.m.selectedPath==null)return 0;
            int i=info.paths?.IndexOf(info.m.selectedPath)??-1;
            return i>=0 && i<127?(byte)(i+1):(byte)0;
        }

        internal TownSpot(){}
        internal TownSpot(int id,GenericCharacter c) : base(id,c.transform.position)
        {
            if(id>=Classmate.first)leg=Leg(c.info);
            if(!c.TryGetComponent(out AIPath path))return;
            Vector2 target=path.destination;
            bool known = Areas.ValidPoint(target.x, target.y);
            if(leg!=0 && c.info.m.selectedPath.walkAround)
                roaming=c.curRandomMovementCoroutine!=null || known && (target-c.info.m.selectedPath.FinalDest()).sqrMagnitude>.01f;
            if(!known || !path.isActiveAndEnabled || !path.canMove || path.reachedEndOfPath ||
                (target-(Vector2)c.transform.position).sqrMagnitude<arriving*arriving)return;
            moving=true;
            toX=target.x;
            toY=target.y;
        }
    }

    internal sealed partial class Session
    {
        // The clock already has them elsewhere, but they're still walking to the door for everyone who was here.
        GameObject WalkingOut(CharacterInfo info,TownSpot p)
        {
            var at=new Vector2(p.x,p.y);
            if((new Vector2(p.toX,p.toY)-at).sqrMagnitude<atTheDoor*atTheDoor)return null;
            Schedule.leaving=(info.id,at);
            try {local.manager.ReconcileActor(info);}
            finally {Schedule.leaving=null;}
            // Now they notice they should be gone and head for the door.
            local.manager.ReconcileActor(info);
            return local.manager.GetCharacterGameObject(info.id);
        }

        float nextTown,fullTown;
        readonly Dictionary<int,TownSpot> previousTown=new Dictionary<int,TownSpot>();
        long townStep,townReceived,townEpoch;
        const float atTheDoor=2; // map units

        bool AnyoneHere() => people.Any(p => p.Key != Me && !p.Value.watching && p.Value.area == area);

        TownSpot PositionOf(GenericCharacter c)
        {
            if (!c || !c.isActiveAndEnabled || !c.info || c.info.m.follow || c.onStairs) return null;
            int id = c.info.id;
            if (CharacterManager.OverrideOwned.Contains(id) ||
                routes.Stop(id, out var wait) && (!wait.walking || wait.stopped)) return null;
            if (c.info is ChildrenInfo kid) id = visitingKids.Number(this, kid);
            return id < 0 ? null : new TownSpot(id, c);
        }

        internal void AtFirstStep(GenericCharacter c)
        {
            if (!running || simulation != Me || !local.manager || local.manager.ActorsPending || !AnyoneHere()) return;
            if (!c.info || !local.characters.TryGetValue(c.info.id, out var actor) || actor != c) return;

            // Grab the walk before the stairs turn off the pathfinder.
            var point = PositionOf(c);
            if (point != null && point.moving) SendTown(new List<TownSpot> { point });
        }

        void TownUpdate()
        {
            if (Now < nextTown || !local.manager || local.manager.ActorsPending) return;
            nextTown = Now + .6f;
            if (!AnyoneHere()) return;
            bool full = Now >= fullTown;
            if (full) fullTown = Now + 3;

            var spots = new List<TownSpot>();
            foreach (var c in local.characters.Values)
            {
                var point = PositionOf(c);
                if (point == null) continue;
                if (!full && previousTown.TryGetValue(point.id, out var old) && !point.moving && !old.moving &&
                    old.leg == point.leg && old.roaming == point.roaming && old.x == point.x && old.y == point.y) continue;
                previousTown[point.id] = point;
                spots.Add(point);
            }
            if (spots.Count > 0) SendTown(spots);
        }

        void SendTown(List<TownSpot> spots)
        {
            var msg=new Parcel{op="town",area=area,epoch=epoch,seq=++townStep,person=people[Me].number,spots=spots};
            if(Hosting) Broadcast(msg,null,false,area);
            else AskHost(msg,false);
        }

        [FromHost("town")]
        void Town(Parcel m) => Town(link.Owner,m);

        [FromGuest("town",limited:false)]
        void Town(string who,Parcel msg)
        {
            if(Hosting)
            {
                msg.area=people[who].area;
                if(!rooms.Owns(msg.area,who,msg.epoch))return;
            }
            var points=msg.spots;
            if (points.Any(p => !Areas.ValidPoint(p.x, p.y) || !Areas.ValidPoint(p.toX, p.toY))) return;
            if(Hosting)Broadcast(msg,who,false,msg.area);
            if(Watching || Hosting && area!=msg.area || epoch!=msg.epoch || simulation==Me || !local.manager || local.manager.ActorsPending ||
               townEpoch==epoch && townReceived>=msg.seq)return;
            townEpoch=epoch;
            townReceived=msg.seq;
            foreach(var p in points)
            {
                bool child=p.id>=Classmate.first;
                int id=child?visitingKids.Actor(this,p.id):p.id;
                if(id<0 || CharacterManager.OverrideOwned.Contains(id))continue;
                if(routes.Stop(id,out var wait) && (!wait.walking || wait.stopped || wait.area!=area))continue;
                var obj=local.manager.GetCharacterGameObject(id);
                if(!obj && !child)
                {
                    var info=local.manager.characterGroup.Get(p.id);
                    if(info && !(info is ChildrenInfo))local.manager.ReconcileActor(info);
                    obj=local.manager.GetCharacterGameObject(p.id);
                    if(!obj && info && p.moving && !(info is ChildrenInfo))obj=WalkingOut(info,p);
                }
                if(!obj || !obj.activeInHierarchy)continue;
                var c=obj.GetComponent<GenericCharacter>();
                if(!c)continue;
                // The next step can arrive before Enforce lets go of the path.
                local.SetHold(c,null);
                local.pace.Forget(c);
                if(!c.info || c.info.m.follow || c.conversation || c.onStairs)continue;
                if(child!=(c.info is ChildrenInfo))continue;
                Vector3 position=c.transform.position;
                var target=new Vector3(p.x,p.y,position.z);
                float gap=(target-position).sqrMagnitude;
                obj.TryGetComponent(out AIPath path);
                // Positions round to 1/50 of a tile.
                bool arrived=path && ((Vector2)(path.destination-target)).sqrMagnitude<=TownSpot.roundedArrival*TownSpot.roundedArrival;
                if(child)
                {
                    // Never pull a child back through a sign on a late update.
                    if(Street.Contains(position)!=Street.Contains(target) || !ChildStep(p,c,path,arrived,gap))continue;
                }
                else if(p.moving && path && c.info.m.selectedPath!=null && !c.awaitingSuccessor)
                {
                    var dest=new Vector3(p.toX,p.toY,0);
                    if(!path.enabled || ((Vector2)(path.destination-dest)).sqrMagnitude>.01f)
                    {
                        path.destination=dest;
                        if(!path.enabled)c.SetWakeUpTrue(false);
                        if(path.isActiveAndEnabled && gap<TownSpot.nearbySquared)path.SearchPath();
                    }
                }
                if(!p.moving && path && path.isActiveAndEnabled && !c.stop && !arrived)
                    c.SetWakeUpFalse();
                if(gap<.25f)continue;
                if(p.moving && gap<TownSpot.nearbySquared && path && path.isActiveAndEnabled && path.canMove &&
                    !path.reachedEndOfPath && Street.Contains(position)==Street.Contains(target))
                {
                    local.pace.Match(c,path,target-position,Now);
                    continue;
                }
                // A late join can put someone a whole street away.
                if(gap<4)target=Vector3.Lerp(position,target,.7f);
                if(path && path.isActiveAndEnabled)path.Teleport(target,gap>=4);
                else c.transform.position=target;
                if(area=="MainScene" && Street.Contains(position)!=Street.Contains(target))
                    StreetCrossing.BringPet(c,target);
            }
        }
    }
}
