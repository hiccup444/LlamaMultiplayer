using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal bool together,smallMaze,extraStars,easierLlama,sureLlama;
        internal int bestFloor,worldSeed,level,groupRun,soloRun;
        int groupFloor=-1; // the furthest anyone got in this group run
        int MazeFlags => (smallMaze?1:0)+(extraStars?2:0)+(easierLlama?4:0)+((int)economy<<3)+(sureLlama?32:0)+(noManure?64:0);
        internal string maze;
        readonly Dictionary<string,HashSet<string>> stars=new Dictionary<string,HashSet<string>>();
        readonly HashSet<string> cleared=new HashSet<string>();
        readonly Dictionary<string,string> chasing=new Dictionary<string,string>(); // and the floor they left
        readonly HashSet<string> leavingFloor=new HashSet<string>();
        internal readonly Dictionary<global::Object,int> spawnedStars=new Dictionary<global::Object,int>();
        internal bool InParty => together && area!=null && area.StartsWith("Forest#group.");

        [FromHost("maze")]
        internal void MazeSettings(Parcel m)
        {
            if(groupRun!=m.count)strays?.NewRun();
            groupRun=m.count;
            bestFloor=(int)m.seq;
            groupFloor=m.pose;
            smallMaze=(m.epoch&1)!=0;
            extraStars=(m.epoch&2)!=0;
            easierLlama=(m.epoch&4)!=0;
            economy=(EconomyMode)(m.epoch>>3&3);
            sureLlama=(m.epoch&32)!=0;
            noManure=(m.epoch&64)!=0;
        }
        internal void SendMaze()
        {
            bestFloor=farm.deepest;
            Broadcast(new Parcel{op="maze",count=groupRun,pose=groupFloor,seq=bestFloor,epoch=MazeFlags});
        }
        internal int StartMaze(Forest forest)
        {
            level=forest.level;
            if(!together && (maze==null || soloRun==0))soloRun++;
            maze="Forest#"+(together?"group":Me)+"."+(together?groupRun:soloRun)+"."+level;
            strays.Enter(together?maze:null);
            return Seeds.For(worldSeed,maze);
        }
        // Walking in from outside starts on the first floor. A group that's further down would never be reached.
        internal void JoinGroup(Forest forest)
        {
            if(maze!=null)return;
            int floor=GroupFloor;
            if(floor<0 || !together || forest.level==floor)return;
            forest.Clear();
            while(forest.level<floor)forest.LevelUp();
        }

        // How far down the group is, or -1 without one.
        internal int GroupFloor
        {
            get
            {
                string run="Forest#group."+groupRun+".";
                int floor=groupFloor; // everyone may be on a goose chase
                foreach(var pair in people)
                    if(pair.Key!=Me && pair.Value.area!=null && pair.Value.area.StartsWith(run) &&
                        int.TryParse(pair.Value.area.Substring(run.Length),out int level))floor=Math.Max(floor,level);
                return floor;
            }
        }

        void VisitMaze(string who,string from,string next)
        {
            leavingFloor.Remove(who);
            VisitFloor(who,from,next);
            if(next=="GeeseMiniGame" && from!=null && from.StartsWith("Forest#group."))chasing[who]=from;
            else chasing.Remove(who);
            if(next!=null && next.StartsWith("Forest#"))
            {
                var parts=next.Split('.');
                if(parts.Length!=3 || !int.TryParse(parts[1],out int run))return;
                if(parts[0]=="Forest#group")
                {
                    if(groupRun!=run)
                    {
                        Tell(who,new Parcel{op="newMaze",area=next,count=groupRun});
                        return;
                    }
                    if(!farm.inForest)Gathering(who);
                    farm.inForest=true;
                }
                else if(parts[0]=="Forest#"+who)
                {
                    var farmer=farm.players[who];
                    if(run==farmer.soloRun+1)farmer.soloRun=run;
                    else if(run!=farmer.soloRun)return;
                }
                else return;
                if(int.TryParse(parts[2],out int floor) && floor<10000)
                {
                    bool deeper=floor>farm.deepest,further=parts[0]=="Forest#group" && floor>groupFloor;
                    if(deeper)farm.deepest=floor;
                    if(further)groupFloor=floor;
                    if(deeper || further)SendMaze();
                }
                if(next.StartsWith("Forest#group."))
                {
                    if(!stars.TryGetValue(next,out var found))stars[next]=found=new HashSet<string>();
                    if(who!=Me)
                    {
                        Send(who,new Parcel{op="stars",area=next,data=Wire.Json(found)});
                        // They could be the first one there, and then they decide which strays come along.
                        Send(who,new Parcel{op="tended",data=Wire.Json(strays.Order)});
                    }
                    else if(found.Count>0)Sweep();
                    geese.SendMissing(who, next);
                    // The group moved on during the chase, or while this floor was loading.
                    if(cleared.Contains(next))
                        Tell(who,new Parcel{op="next",area=next});
                }
            }
            if(from==null || !(from.StartsWith("Forest#group.") || from=="GeeseMiniGame") || chasing.Count>0 || people.Values.Any(p=>p.area!=null && p.area.StartsWith("Forest#group.")))return;
            if(!farm.inForest)return;
            farm.inForest=false;
            groupRun=++farm.groupRun;
            groupFloor=-1;
            descents.Clear();
            cleared.Clear();
            stars.Clear();
            geese.EndRun();
            EndGroupStrays();
            SendMaze();
        }

        internal static string StarKey(Vector3 pos,int index) => Mathf.RoundToInt(pos.x*4)+","+Mathf.RoundToInt(pos.y*4)+","+index;
        internal void PickStar(global::Object star)
        {
            var pos=star.transform.position;
            if(!spawnedStars.TryGetValue(star,out int index))return;
            AskHost(MazeAction("star",area,pos,index));
        }
        [FromGuest("star")]
        void Star(string who,Parcel m)
        {
            if(paused || m.area==null || people[who].area!=m.area || !InReach(m,5) ||
               !stars.TryGetValue(m.area,out var found) || cleared.Contains(m.area) || found.Count>=4096)return;
            if(m.count<0 || m.count>4096 || !found.Add(StarKey(new Vector2(m.x,m.y),m.count)))return;
            var update=new Parcel{op="star",area=m.area,key=StarKey(new Vector2(m.x,m.y),m.count)};
            Broadcast(update,onlyArea:m.area);
            if(area==m.area)Sweep();
        }
        [FromHost("star")]
        void StarUpdate(Parcel m)
        {
            if(m.area!=area || !InParty)return;
            if(!stars.TryGetValue(area,out var found))stars[area]=found=new HashSet<string>();
            if(found.Add(m.key))Sweep();
        }
        [FromHost("stars")]
        void FloorStars(Parcel m)
        {
            if(m.area!=area)return;
            stars[m.area]=Wire.Read<HashSet<string>>(m.data);
            Sweep();
        }
        void Sweep()
        {
            if(!InParty || !stars.TryGetValue(area,out var found))return;
            foreach(var row in spawnedStars)
                if(row.Key && found.Contains(StarKey(row.Key.transform.position,row.Value)))
                    row.Key.gameObject.SetActive(false);
        }
        internal void Statue(LlamaStatue statue)
        {
            int need=statue.forest.starCount;
            int count=stars.TryGetValue(area,out var found)?found.Count:0;
            if(count<need){plugin.Note("Group stars: "+count+" / "+need);return;}
            string here=area;
            var pos=statue.transform.position;
            if(Descending){AskHost(MazeAction("advance",here,pos));return;}
            var canvas=GameMenu;
            if(!canvas)return;
            canvas.InitiateConfirmation(Language.Say("Take everyone on this floor to the next area?"),true,null,()=>{
                AskHost(MazeAction("advance",here,pos));
            });
        }

        [FromGuest("advance")]
        void Advance(string who,Parcel m)
        {
            if(paused || m.area==null || m.area!=people[who].area || !InReach(m,6) ||
                !stars.TryGetValue(m.area,out var found) || !int.TryParse(m.area.Split('.').Last(),out int floor) ||
                floor<0 || floor>10000 || found.Count<(floor+1)*2 || leavingFloor.Contains(who))return;
            AskToDescend(who,m.area);
        }

        void Descend(string from)
        {
            int floor=int.Parse(from.Split('.').Last());
            foreach(var person in people)if(person.Value.area==from)leavingFloor.Add(person.Key);
            bool paid=!cleared.Add(from);
            var item=native.Bag.itemDictionaryx.TryGet("Star");
            float share=0;
            if(item && !paid)
            {
                float reward=item.SellValue()*(floor+1)*2;
                share=reward/(people.Values.Count(p=>p.area==from)+chasing.Values.Count(floorLeft=>floorLeft==from));
                ((FloatValue)native.game.objects[Native.money]).initialValue+=reward;
                Scan(true);
                RefreshWorld(Native.money);
            }
            Broadcast(new Parcel{op="next",area=from,x=share},onlyArea:from);
            if(area==from)NextFloor(new Parcel{area=from,x=share});
            // Someone running from a goose helped too. They catch up with the group when they get back.
            if(share>0)foreach(var runner in chasing)
                if(runner.Value==from)Tell(runner.Key,new Parcel{op="share",x=share});
        }

        [FromHost("share")]
        void StarShare(Parcel m)
        {
            native.Person.AddEarnedMoney(m.x);
            Touch(Native.player);
        }

        // Let everyone finish what they're doing, including a goose chase.
        string nextFloor,reloadFloor;
        [FromHost("next")]
        void NextFloor(Parcel m)
        {
            // The wallet is shared, but the day's report and some letters go by what each person earned.
            if(m.x>0)StarShare(m);
            if(m.area==area || (area=="GeeseMiniGame" && m.area==maze))nextFloor=m.area;
        }
        [FromHost("newMaze")]
        void NewMaze(Parcel m)
        {
            groupRun=m.count;
            if(m.area==area)reloadFloor=m.area;
        }
        void FollowGroup()
        {
            if(reloadFloor!=null && area==reloadFloor)
            {
                if(!FreeToMove() || pending)return;
                nextFloor=reloadFloor=maze=null;
                plugin.Note("That run ended. Loading the new group maze.");
                Loader.Load(Loader.Scene.Forest);
                return;
            }
            reloadFloor=null;
            if(nextFloor==null || area=="GeeseMiniGame")return;
            if(area!=nextFloor || !InParty){nextFloor=null;return;}
            if(!FreeToMove() || pending)return;
            nextFloor=null;
            var statue=UnityEngine.Object.FindFirstObjectByType<LlamaStatue>();
            if(!statue)return;
            statue.StartCoroutine((IEnumerator)AccessTools.Method(typeof(LlamaStatue),"NextLevel").Invoke(statue,null));
        }
    }

    [HarmonyPatch(typeof(ForestGeneration),"StartForest")]
    static class FloorSeed
    {
        static void Prefix(ForestGeneration __instance,out UnityEngine.Random.State? __state)
        {
            __state=null;
            var s=Plugin.Current;
            if(s==null || !s.running)return;
            __state=UnityEngine.Random.state;
            s.spawnedStars.Clear();
            s.JoinGroup(__instance.forest);
        }
        static void Finalizer(UnityEngine.Random.State? __state)
        {
            if(__state.HasValue)UnityEngine.Random.state=__state.Value;
        }
        static int Seed(ForestGeneration source)
        {
            var s=Plugin.Current;
            return s!=null && s.running?s.StartMaze(source.forest):Environment.TickCount;
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var clock=AccessTools.PropertyGetter(typeof(Environment),"TickCount");
            foreach(var op in code)
            {
                if(!op.Calls(clock)){yield return op;continue;}
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(FloorSeed),"Seed"));
            }
        }
    }
    [HarmonyPatch(typeof(ForestGeneration),"RemoveCollectedStars")]
    static class ReturnFromChase
    {
        static bool Prefix() => Plugin.Current?.together!=true;
    }

    [HarmonyPatch(typeof(SpawnObject),"generatePrefab")]
    static class StarOrder
    {
        static void Postfix(SpawnObject __instance,string name)
        {
            var s=Plugin.Current;
            if(s==null || !s.together || name!="STAR" || __instance.spawnedObjects.Count==0)return;
            var go=__instance.spawnedObjects[__instance.spawnedObjects.Count-1];
            if(go && go.TryGetComponent<global::Object>(out var star))s.spawnedStars[star]=s.spawnedStars.Count;
        }
    }

    [HarmonyPatch(typeof(GameWideSettings),"SmallerMazes",MethodType.Getter)]
    static class Size
    {
        static void Postfix(ref bool __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && s.together)__result=s.smallMaze;
        }
    }
    [HarmonyPatch(typeof(GameWideSettings),"EasierLlama",MethodType.Getter)]
    static class LlamaChance
    {
        static void Postfix(ref bool __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && s.together)__result=s.easierLlama;
        }
    }
    [HarmonyPatch(typeof(GameWideSettings),"GuaranteeLlama",MethodType.Getter)]
    static class SureLlama
    {
        static void Postfix(ref bool __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && s.together)__result=s.sureLlama;
        }
    }
    [HarmonyPatch(typeof(GameWideSettings),"MoreStars",MethodType.Getter)]
    static class Extras
    {
        static void Postfix(ref bool __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && s.together)__result=s.extraStars;
        }
    }
    [HarmonyPatch(typeof(global::Object),"Pickup")]
    static class CollectStar
    {
        static bool Prefix(global::Object __instance)
        {
            var s=Plugin.Current;
            if(s==null || !s.InParty || !__instance.item || __instance.item.Id!="Star")return true;
            s.PickStar(__instance);
            return false;
        }
    }
    [HarmonyPatch(typeof(LlamaStatue),"PromptCalculateStars")]
    static class GroupStatue
    {
        static bool Prefix(LlamaStatue __instance)
        {
            var s=Plugin.Current;
            if(s==null || !s.InParty)return true;
            s.Statue(__instance);
            return false;
        }
    }
}
