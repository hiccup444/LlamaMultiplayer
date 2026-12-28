using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    // Someone else got the talk prompt while we were still walking.
    internal sealed class TownPause
    {
        internal readonly GenericCharacter person;
        readonly AIPath path;
        readonly bool moving;
        Vector3 target;
        Direction? facing;
        bool approaching, wake;

        internal TownPause(GenericCharacter c)
        {
            person=c;
            path=c.GetComponent<AIPath>();
            moving=path && path.canMove;
            if(moving)path.canMove=false;
        }

        internal void At(Delay hold)
        {
            var here=person.transform.position;
            target=new Vector3(hold.x,hold.y,here.z);
            facing=hold.facing;
            float gap=(target-here).sqrMagnitude;
            bool crossing=hold.area=="MainScene" && Street.Contains(here)!=Street.Contains(target);
            // A blocked route can take a few steps to reach us.
            float limit=hold.walking ? TownSpot.nearbySquared : 9;
            approaching=gap>.001f && gap<limit && !crossing && !person.onStairs && !person.conversation;
            if(approaching)return;
            if(gap>.001f && path && path.isActiveAndEnabled)path.Teleport(target,false);
            else person.transform.position=target;
            if(crossing)StreetCrossing.BringPet(person,target);
            Rest();
        }

        internal void Step()
        {
            if(!approaching || person.onStairs || person.conversation)return;
            var from=person.transform.position;
            var next=Vector3.MoveTowards(from,target,4*Mathf.Min(Time.deltaTime,.04f));
            if(!person.stop)person.changeAnim(target-from);
            person.transform.position=next;
            if(next!=target)return;
            approaching=false;
            if(path && path.isActiveAndEnabled)path.Teleport(target,false);
            Rest();
        }

        void Rest()
        {
            if(!facing.HasValue || !moving || person.conversation || person.onStairs)return;
            if(!person.stop)
            {
                wake=true;
                person.SetWakeUpFalse(facing.Value);
            }
            else if(WaitPoint.Facing(person)!=facing.Value)person.FaceDirection(facing.Value);
        }

        internal void Resume()
        {
            if(!path || !moving)return;
            if(approaching && person && path.isActiveAndEnabled)path.Teleport(person.transform.position,false);
            path.canMove=true;
            if(wake && person && person.isActiveAndEnabled && person.info && person.stop && !person.playerInRange &&
                !person.conversation && !person.onStairs && !person.ApproachPaused)
                person.SetWakeUpTrue(false);
        }
    }
}
