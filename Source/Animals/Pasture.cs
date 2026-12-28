using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        float nextRange;
        readonly List<Member> farmers=new List<Member>(8);

        internal bool KeepInRange(AnimalList list)
        {
            if(!running || Watching || area!="MainScene" || !list.optimize || !list.target ||
                list.curAnimals!=native.game.objects[Native.herd] || SceneTransition.transitionInProgress)return false;
            if(Now<nextRange)return true;
            nextRange=Now+.25f;
            farmers.Clear();
            foreach(var pair in people)
            {
                var p=pair.Value;
                if(p.area!=area || p.watching)continue;
                farmers.Add(p);
            }

            Vector2 center=list.target.position;
            float radius=list.distance*list.distance;
            list.targetPastPosition=center;
            foreach(var go in list.list)
            {
                if(!go || !go.TryGetComponent(out GenericAnimal actor))continue;
                var animal=actor.animalTrait;
                if(animal==null)continue;
                Vector2 pos=go.transform.position;
                bool nearby=(pos-center).sqrMagnitude<=radius;
                if(!animal.characterOwned)
                {
                    local.Track(actor);
                    // The farmer running the area may be at the other end of the farm.
                    foreach(var farmer in farmers)
                    {
                        if(nearby)break;
                        var location=new Vector2(farmer.x,farmer.y);
                        nearby=(pos-location).sqrMagnitude<=radius || farmer.screen.w>0 && farmer.screen.Contains(pos,7);
                    }
                }
                if(!nearby && go.activeSelf && !animal.characterOwned && !animal.follow && !actor.ridden)
                    go.SetActive(false);
                else if(nearby && !go.activeSelf)
                {
                    go.SetActive(true);
                    if(list.curTime && (list.curTime.IsCurrentTimeGreaterEqual("22:00") || list.curTime.IsCurrentTimeSmallerEqual("6:20")))
                        actor.StartCoroutine(actor.SleepTimer());
                }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(AnimalList),"Update")]
    static class FarmRange
    {
        static bool Prefix(AnimalList __instance) => Plugin.Current?.KeepInRange(__instance)!=true;
    }
}
