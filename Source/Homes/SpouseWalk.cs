using System.Collections.Generic;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    static class SpouseWalk
    {
        const string town="MainScene",house="PlayerHouse";
        const int day=1440;

        // Borrow time from home, keeping work and school on time. Andy goes home twice.
        internal static void Move(int door,ref List<CharacterPath> paths,ref string[] times)
        {
            if(paths==null || times==null || times.Length!=paths.Count || !paths.Exists(p=>p?.scene==house))return;
            var hours=new List<string>(times.Length+2);
            var route=new List<CharacterPath>(times.Length+2);
            var here=Street.Door(door);
            var entry=Street.FarmEntry;
            var address=Homes.Room(door);
            int walk=door<=4?50:30;
            for(int i=0;i<paths.Count;i++)
            {
                int last=(i+paths.Count-1)%paths.Count,next=(i+1)%paths.Count;
                var leg=(CharacterPath)paths[i].Clone();
                string time=times[i];
                if(leg.scene==town)
                {
                    if(paths[last].scene==house && leg.src)leg.startBeyondSrcBy=Street.FarmTurn-leg.src.value;
                    if(paths[next].scene==house && leg.dest)leg.goBeyondDestBy=Street.FarmTurn-leg.dest.value;
                }
                else if(leg.scene==house)
                {
                    leg.scene=address;
                    if(paths[last].scene==town)
                    {
                        int minutes=Allowance(walk,time,times[next]);
                        // Fit the street into the last walk before midnight.
                        if(Minutes(time)+minutes>=day && paths[next].scene==house && Minutes(time)-Minutes(times[last])>=20)
                        {
                            minutes=Allowance(walk,times[last],time);
                            hours.Add(Shift(time,-minutes));
                        }
                        else
                        {
                            hours.Add(time);
                            time=Shift(time,minutes);
                        }
                        route.Add(Street.Leg(paths[last].dest,entry,here,minutes));
                    }
                    if(paths[next].scene==town)
                    {
                        int minutes=Allowance(walk,times[last],time);
                        hours.Add(Shift(time,-minutes));
                        route.Add(leg);
                        time=Shift(times[next],-minutes);
                        leg=Street.Leg(paths[next].src,here,entry,minutes);
                    }
                }
                route.Add(leg);
                hours.Add(time);
            }
            paths=route;
            times=hours.ToArray();
        }

        static int Minutes(string time)=>int.Parse(time.Substring(0,2))*60+int.Parse(time.Substring(3));

        static int Allowance(int walk,string start,string end)
        {
            int gap=(Minutes(end)-Minutes(start)+day)%day;
            return Mathf.Min(walk,Mathf.Max(10,(gap-10)/20*10));
        }

        static string Shift(string time,int change)
        {
            int t=(Minutes(time)+change+day)%day;
            return $"{t/60:00}:{t%60:00}";
        }
    }

    // The farm and the street share a scene. Walking from one to the other would cross empty space.
    [HarmonyPatch(typeof(GenericCharacter),"SetWakeUpTrue")]
    static class StreetCrossing
    {
        // Depart builds a temporary path straight to the door if a player held up the walk.
        internal static Vector2 Start(Vector2 from,Vector2 to,string departingTo)
        {
            if(string.IsNullOrEmpty(departingTo) || Street.Contains(from)==Street.Contains(to))return from;
            return Street.Contains(to)?Street.FarmEntry:Street.FarmTurn;
        }

        static bool Sign(Vector2 from,Vector2 to)
        {
            // Destinations on the wire are rounded to 1/256 of a tile.
            bool Across(Vector2 turn,Vector2 entry)=>(from-turn).sqrMagnitude<.0001f && (to-entry).sqrMagnitude<.0001f;
            return Across(Street.FarmTurn,Street.FarmEntry) || Across(Street.FarmEntry,Street.FarmTurn) ||
                   Across(Street.WaterTurn,Street.WaterEntry) || Across(Street.WaterEntry,Street.WaterTurn);
        }

        // On fast days the next leg can start before the walker reaches the sign.
        internal static void Arrived(GenericCharacter c)
        {
            var leg=c.info.m.selectedPath;
            if(leg?.scene!="MainScene" || !leg.src || !leg.dest || c.awaitingSuccessor || c.info.m.follow)return;
            var from=Start(leg.SrcLocation(),leg.FinalDest(),c.departingTo);
            if(Street.Contains(c.transform.position)==Street.Contains(from) ||
                !c.TryGetComponent(out AIPath ai) || !Sign(ai.destination,from))return;
            c.UnsetPathAnim();
            ai.destination=leg.FinalDest();
            c.SetWakeUpTrue();
        }

        static void Prefix(GenericCharacter __instance,ref bool setSelectedPathAsDestination)
        {
            if(!setSelectedPathAsDestination || Plugin.Current?.homes==null || !__instance.info ||
                __instance.awaitingSuccessor || __instance.onStairs || __instance.info.m.follow)return;
            var leg=__instance.info.m.selectedPath;
            if(leg?.scene!="MainScene" || !leg.src || !leg.dest)return;
            var to=leg.FinalDest();
            var from=Start(leg.SrcLocation(),to,__instance.departingTo);
            if(Street.Contains(from)==Street.Contains(__instance.transform.position))return;
            if(SceneController.ActiveSceneName()!="MainScene" || CharacterManager.OverrideOwned.Contains(__instance.info.id))return;
            if(__instance.TryGetComponent(out AIPath ai) && Sign(ai.destination,from) &&
                ((Vector2)(ai.destination-__instance.transform.position)).sqrMagnitude>1)
            {
                setSelectedPathAsDestination=false;
                return;
            }
            if(ai && ai.isActiveAndEnabled)
            {
                ai.destination=to;
                ai.Teleport(from);
            }
            else __instance.transform.position=from;
            BringPet(__instance,from);
        }

        internal static void BringPet(GenericCharacter c,Vector2 at)
        {
            var pet=c.followingAnimal;
            if(!pet || Street.Contains(pet.transform.position)==Street.Contains(at))return;
            var here=at+Vector2.down*.4f;
            if(pet.aiPath && pet.aiPath.isActiveAndEnabled)pet.aiPath.Teleport(here);
            else pet.transform.position=here;
        }
    }

    [HarmonyPatch(typeof(CurLocation),"TryMainSceneDoor")]
    static class HousePin
    {
        static void Postfix(string scene,ref Vector2 door)
        {
            if(Plugin.Current?.homes!=null && Homes.Parse(scene)>0)door=Street.FarmTurn;
        }
    }
}
