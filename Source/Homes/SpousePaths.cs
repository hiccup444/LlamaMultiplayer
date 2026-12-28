using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Use the same schedule for visitors. Dialogue still uses their own relationship.
    [HarmonyPatch(typeof(CharacterManager),"SetEffectiveSchedule")]
    static class SpousePaths
    {
        enum Route { Spouse, Default, Relative }

        struct Original
        {
            internal bool married;
            internal Route kind;
            internal string[] times;
            internal List<CharacterPath> paths;
        }

        static void Prefix(CharacterManager __instance,CharacterInfo info,out Original __state)
        {
            __state=new Original{married=info.m.married};
            var session=Plugin.Current;
            if(session==null || info is ChildrenInfo && info.id>=Classmate.first)return;
            if(session.homes==null)
            {
                if(session.married.Contains(info.id))info.m.married=true;
                return;
            }

            int door=Homes.Spouse(info.id);
            info.m.married=door>=0;
            if(door>0)
            {
                __state.kind=Route.Spouse;
                __state.paths=info.pathsMarried;
                __state.times=info.travelTimesMarried;
                SpouseWalk.Move(door,ref info.pathsMarried,ref info.travelTimesMarried);
            }
            else if(info is ChildrenInfo child)
            {
                __state.kind=Route.Default;
                __state.paths=info.defaultPaths;
                __state.times=info.defaultTravelTimes;
                var pupil=session.visitingKids.Mine(session,child);
                if(pupil!=null)School.Route(pupil,ref info.defaultPaths,ref info.defaultTravelTimes);
                else if(Homes.Mine>0)SpouseWalk.Move(Homes.Mine,ref info.defaultPaths,ref info.defaultTravelTimes);
            }
            else if(door<0 && Relative(__instance,info,out int family) && family>0 && Homes.Level(family)>=2)
            {
                __state.kind=Route.Relative;
                __state.paths=info.pathsSpecial;
                __state.times=info.travelTimesSpecial;
                SpouseWalk.Move(family,ref info.pathsSpecial,ref info.travelTimesSpecial);
            }
            else if(door<0 && session.WalksOpen)
            {
                __state.kind=Route.Default;
                __state.paths=info.defaultPaths;
                __state.times=info.defaultTravelTimes;
                GreenWalk.Through(info,ref info.defaultPaths,ref info.defaultTravelTimes);
            }
        }

        static void Finalizer(CharacterInfo info,Original __state)
        {
            info.m.married=__state.married;
            if(__state.paths==null)return;
            switch(__state.kind)
            {
                case Route.Spouse:
                    info.pathsMarried=__state.paths;
                    info.travelTimesMarried=__state.times;
                    break;
                case Route.Default:
                    info.defaultPaths=__state.paths;
                    info.defaultTravelTimes=__state.times;
                    break;
                case Route.Relative:
                    info.pathsSpecial=__state.paths;
                    info.travelTimesSpecial=__state.times;
                    break;
            }
        }

        // Joshie moves with Colin once there's a room for him.
        static bool Relative(CharacterManager manager,CharacterInfo info,out int door)
        {
            door=-1;
            string id=info.specialEventId;
            if(string.IsNullOrEmpty(id) || !id.EndsWith("Marry",StringComparison.Ordinal) ||
                info.pathsSpecial==null || !info.pathsSpecial.Exists(p=>p?.scene=="PlayerHouse"))return false;
            foreach(var npc in manager.characterGroup.charactersWithoutChildren)
                if(npc && npc.LocName()+"Marry"==id)
                {
                    door=Homes.Spouse(npc.id);
                    return true;
                }
            return false;
        }

        [HarmonyPatch(typeof(CharacterManager),"WaitsForKidsRoom")]
        static class Nursery
        {
            static bool Prefix(CharacterManager __instance,CharacterInfo info,ref bool __result)
            {
                if(Plugin.Current?.homes==null || !Relative(__instance,info,out int door))return true;
                __result=door<0 || Homes.Level(door)<2;
                return false;
            }
        }

        internal static void Door(int slot,Transform parent)
        {
            var go=new GameObject("Family entrance");
            go.transform.SetParent(parent,false);
            go.transform.position=Street.Door(slot)+Vector2.up*.5f;
            var trigger=go.AddComponent<BoxCollider2D>();
            trigger.isTrigger=true;
            trigger.size=new Vector2(1.2f,1);
            var door=go.AddComponent<SceneTransition>();
            door.charactersOnly=true;
            door.buildingDestination=Homes.Room(slot);
        }
    }
}
