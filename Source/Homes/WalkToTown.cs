using System;
using System.Collections.Generic;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    static partial class Street
    {
        // Stopping beside a sibling checks the grid directly, without asking for a path.
        [HarmonyPatch(typeof(Children),"TrySettle")]
        static class Spacing
        {
            static void Prefix(Children __instance,out (Seeker seeker,GraphMask mask) __state)
            {
                __state=default;
                if(grid==null || !Contains(__instance.transform.position) || !__instance.TryGetComponent(out Seeker seeker))return;
                __state=(seeker,seeker.graphMask);
                seeker.graphMask=GraphMask.FromGraph(grid);
            }

            static void Finalizer((Seeker seeker,GraphMask mask) __state)
            {
                if(__state.seeker)__state.seeker.graphMask=__state.mask;
            }
        }
    }

    // The parent is already being sent. Let the same follower AI handle the walk here.
    internal sealed class WalkToTown
    {
        readonly string parent;
        readonly Children model;
        readonly int place;
        readonly List<Children> siblings;
        Children actor;
        WalkingChild walk;

        internal WalkToTown(string parent,Children model,int place,List<Children> siblings)
        {
            this.parent=parent;
            this.model=model;
            this.place=place;
            this.siblings=siblings;
        }

        internal void Clear()
        {
            if(!actor)return;
            actor.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(actor.gameObject);
        }

        internal void Draw(CharacterManager town,Avatars avatars)
        {
            var farmer=avatars.Find(parent);
            if(!farmer || !model)
            {
                // The card needs this actor until the visitor closes it.
                if(!actor || !actor.conversation)Clear();
                return;
            }
            model.transform.position=farmer.position;
            if(actor)
            {
                if(Street.Contains(actor.transform.position)!=Street.Contains(farmer.position))
                    Cross(actor,farmer.position);
                walk.MatchPace();
                return;
            }
            actor=UnityEngine.Object.Instantiate(model,farmer.position,Quaternion.identity);
            actor.characterManager=town;
            actor.spawnAnimal=town.spawnAnimal;
            walk=actor.gameObject.AddComponent<WalkingChild>();
            walk.parent=model.transform;
            walk.slot=place;
            walk.siblings=siblings;
            actor.gameObject.SetActive(true);
        }

        static readonly Func<int,Vector3> offset=AccessTools.MethodDelegate<Func<int,Vector3>>(
            AccessTools.Method(typeof(Children),"RowOffset"));
        static readonly Func<Children,Vector3,bool> inWall=AccessTools.MethodDelegate<Func<Children,Vector3,bool>>(
            AccessTools.Method(typeof(Children),"InWall"));

        // The two path grids don't touch. Take the same shortcut as the farmer.
        internal static void Cross(Children child,Vector2 to)
        {
            child.SetWakeUpTrueFollow();
            var path=child.GetComponent<Pathfinding.AIPath>();
            path.destination=to;
            var spot=(Vector3)to+offset(child.FollowSlot());
            path.Teleport(inWall(child,spot)?(Vector3)to:spot);
        }
    }

    sealed class WalkingChild:MonoBehaviour
    {
        internal Transform parent;
        internal int slot;
        internal List<Children> siblings;
        Pathfinding.AIPath path;
        Vector2 last;
        float sampled;

        void OnEnable()=>siblings.Add(GetComponent<Children>());
        void OnDisable()=>siblings.Remove(GetComponent<Children>());

        // The town's follower list belongs to the local player.
        [HarmonyPatch(typeof(Children),"LiveFollowers")]
        static class Companions
        {
            static bool Prefix(Children __instance,ref IEnumerable<Children> __result)
            {
                if(!__instance.TryGetComponent(out WalkingChild walk))return true;
                __result=walk.siblings;
                return false;
            }
        }

        internal void MatchPace()
        {
            if(!path || !path.enabled)return;
            float now=Time.time;
            float elapsed=now-sampled;
            if(elapsed<.25f)return;
            var hero=Plugin.Current.hero;
            Vector2 here=parent.position;
            float speed=(here-last).magnitude/elapsed;
            if(sampled>0 && speed>1 && hero)
            {
                bool running=speed>(hero.defaultSpeed+hero.defaultRunSpeed)*.5f;
                path.maxSpeed=.85f*(running?hero.followRunSpeed:hero.followWalkSpeed);
            }
            sampled=now;
            last=here;
        }

        [HarmonyPatch(typeof(GenericCharacter),"setControllers")]
        static class Target
        {
            static void Postfix(GenericCharacter __instance)
            {
                if(__instance is Children && __instance.TryGetComponent(out WalkingChild walk))
                    __instance.target=walk.parent;
            }
        }

        // The remote farmer has no PlayerMovement, so vanilla falls back to a slow walk.
        [HarmonyPatch(typeof(Children),"SetWakeUpTrueFollow")]
        static class Pace
        {
            static void Postfix(Children __instance,Pathfinding.AIPath ___aipath)
            {
                if(__instance.TryGetComponent(out WalkingChild walk) && Plugin.Current?.hero is PlayerMovement hero)
                {
                    walk.path=___aipath;
                    ___aipath.maxSpeed=.85f*hero.followWalkSpeed;
                }
            }
        }

        [HarmonyPatch(typeof(Children),"FollowSlot")]
        static class Order
        {
            static void Postfix(Children __instance,ref int __result)
            {
                if(__instance.TryGetComponent(out WalkingChild walk))__result=walk.slot;
            }
        }
    }
}
