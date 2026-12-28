using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using HarmonyLib;

namespace LlamaCoop
{
    sealed class AdoptionProgress
    {
        public int day,today,total,milestone;
        public string farmer;
        public Dictionary<string,int> by; // who adopted out how many today

        internal int Today(int date) => day==date?today:0;
        internal int By(string who,int date) => day==date && by!=null && by.TryGetValue(who,out int count)?count:0;

        internal static AdoptionProgress FromSlot(string clock,string json)
        {
            var player=JObject.Parse(json);
            return new AdoptionProgress
            {
                day=(int)JObject.Parse(clock)["days"],
                total=(int?)player["totalAdoption"]??0,
                today=(int?)player["dailyAdoption"]??0
            };
        }

        // Someone who missed a morning still gets the reputation from their last day.
        internal string WithTotals(string json,Farmer farmer,int date)
        {
            var p=JObject.Parse(json);
            p["totalAdoption"]=total;
            bool missed=farmer.lastVisit>=0 && farmer.lastVisit!=date;
            p["dailyAdoption"]=!missed?Today(date):farmer.adoptedDay==farmer.lastVisit?farmer.adopted:0;
            return Native.Compact(p);
        }

        static HashSet<int> Adopted(string json)
        {
            var pets=new HashSet<int>();
            foreach(var pet in JObject.Parse(json)["animalDict"]["values"])
                if((int)pet["status"]==(int)AnimalStatus.ADOPTED)pets.Add((int)pet["id"]);
            return pets;
        }

        internal AdoptionProgress Add(string before,string after,int date,string who)
        {
            var pets=Adopted(after);
            pets.ExceptWith(Adopted(before));
            if(pets.Count==0)return this;
            var next=new AdoptionProgress{total=total+pets.Count,day=date,today=Today(date)+pets.Count,
                milestone=milestone,farmer=farmer,
                by=day==date && by!=null?new Dictionary<string,int>(by):new Dictionary<string,int>()};
            next.by[who]=By(who,date)+pets.Count;
            foreach(var quest in QuestController.WishingMooncakeQuests)
            {
                if(!int.TryParse(quest.Substring(5),out int goal) || goal<=total || goal>next.total)continue;
                next.milestone=goal;
                next.farmer=who;
            }
            return next;
        }
    }

    internal sealed partial class Session
    {
        internal AdoptionProgress adoptions;

        internal void ShowAdoptions(AdoptionProgress progress)
        {
            adoptions=progress;
            // The goodbye checks the exact count twice, several seconds apart.
            if(adoption && native.Person.totalAdoption<progress.total)return;
            native.Person.totalAdoption=progress.total;
            native.Person.dailyAdoption=progress.Today(native.Clock.days);
            redrawJobs=true;
        }

        internal bool CanClaimMilestone(string id)
        {
            if(!running || adoptions==null || string.IsNullOrEmpty(id) || !id.StartsWith("Adopt",System.StringComparison.Ordinal))return true;
            if(!int.TryParse(id.Substring(5),out int goal) || native.Person.totalAdoption>adoptions.total)return true;
            if(goal>adoptions.total)return false;
            if(goal==adoptions.milestone && adoptions.farmer!=null && people.ContainsKey(adoptions.farmer))
                return adoptions.farmer==Me;
            return Hosting;
        }
    }

    // The count is shared so jobs and milestones work. The report pays reputation, and that's personal.
    [HarmonyPatch(typeof(DayUpdater),"updateModal")]
    static class OwnAdoptions
    {
        internal static int shared=-1; // the farm's count, or -1 outside the report

        static void Prefix(Player player,out int __state)
        {
            __state=player.dailyAdoption;
            var s=Plugin.Current;
            shared=-1;
            if(s==null || !s.running || s.adoptions?.by==null || __state==0)return;
            shared=__state;
            player.dailyAdoption=s.adoptions.By(s.Me,s.adoptions.day);
        }

        static void Finalizer(Player player,int __state)
        {
            if(shared>=0)player.dailyAdoption=__state;
            shared=-1;
        }
    }

    // The report's news compares the farm's total before and after today.
    [HarmonyPatch(typeof(DayUpdater),"SetUpGossip")]
    static class AdoptionNews
    {
        static void Prefix(out int __state)
        {
            __state=0;
            if(OwnAdoptions.shared<0)return;
            var me=Plugin.Current.native.Person;
            __state=me.dailyAdoption;
            me.dailyAdoption=OwnAdoptions.shared;
        }

        static void Finalizer(int __state)
        {
            if(OwnAdoptions.shared>=0)Plugin.Current.native.Person.dailyAdoption=__state;
        }
    }

    // Opening the to-do list can pay a story reward before the cutscene ends.
    [HarmonyPatch(typeof(QuestController),"CompleteQuest")]
    static class AdoptionReward
    {
        static bool Prefix(string __0) => Plugin.Current?.CanClaimMilestone(__0)!=false;
    }
}
