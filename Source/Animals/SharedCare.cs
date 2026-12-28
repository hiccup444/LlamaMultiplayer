using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Two people can look after the same animal at once. Breeding, homes and names still go to whoever was first.
    static class SharedCare
    {
        const float petLove=5; // only the first pet of the day adds friendship
        const float maxHealth=100;
        const int mostGifts=3; // a day, the game's own limit
        static readonly HashSet<string> counts=new HashSet<string>{"love","health","petsDaily","presentsDaily"};
        static readonly HashSet<string> latest=new HashSet<string>{"mood","moodKey","moodId"};
        static readonly HashSet<string> ticks=new HashSet<string>{"walked","bathed","oceanCleaned","appleCaught"};
        static readonly HashSet<string> games=new HashSet<string>{"bathed","oceanCleaned","appleCaught"}; // these pay, once a day for each animal
        static readonly HashSet<string> motion=new HashSet<string>{"location","target"};

        internal static bool Merge(JObject live,JObject before,JObject after)
        {
            // Removing the last trait leaves no field to visit below.
            if(before[Coats.field]!=null && after[Coats.field]==null && live[Coats.field]!=null)
            {
                if(!JToken.DeepEquals(live[Coats.field],before[Coats.field]))return false;
                live.Remove(Coats.field);
            }
            bool pettedTwice=Number(before,"petsDaily")==0 && Number(live,"petsDaily")>0 && Number(after,"petsDaily")>0;
            foreach(var field in after.Properties())
            {
                string key=field.Name;
                var was=before[key];
                if(JToken.DeepEquals(was,field.Value))continue;
                if(games.Contains(key) && (bool?)live[key]==true && (bool)field.Value)return false;
                if(JToken.DeepEquals(live[key],was) || latest.Contains(key) || ticks.Contains(key))live[key]=field.Value;
                else if(counts.Contains(key))
                {
                    float sum=Number(live,key)+(float)field.Value-(float)was;
                    if(key=="love" && pettedTwice)sum-=petLove;
                    if(key=="presentsDaily" && sum>mostGifts)return false;
                    if(key=="health")sum=Math.Min(sum,maxHealth);
                    live[key]=field.Value.Type==JTokenType.Integer?(JToken)(int)sum:sum;
                }
                else if(!motion.Contains(key) && !JToken.DeepEquals(live[key],field.Value))return false;
            }
            return true;
        }

        // Whether someone else already healed what this would have healed.
        internal static bool Overheals(HerdRecords herd,string edits)
        {
            foreach(var edit in JObject.Parse(edits).Properties())
            {
                if(edit.Name=="types" || !(edit.Value[0] is JObject before) || !(edit.Value[1] is JObject after))continue;
                float gain=Number(after,"health")-Number(before,"health");
                string record=herd[int.Parse(edit.Name)];
                if(gain>0 && record!=null && Number(JObject.Parse(record),"health")+gain>maxHealth)return true;
            }
            return false;
        }

        // Whether someone looked after an animal that's leaving here. A boarded one comes back, so that can't get lost.
        internal static bool Forgets(HerdRecords herd,string edits)
        {
            foreach(var edit in JObject.Parse(edits).Properties())
            {
                if(edit.Name=="types" || !(edit.Value[0] is JObject before) || edit.Value[1] is JObject)continue;
                string record=herd[int.Parse(edit.Name)];
                if(record==null)continue;
                var live=JObject.Parse(record);
                foreach(string key in counts)if(!JToken.DeepEquals(live[key],before[key]))return true;
                foreach(string key in ticks)if(!JToken.DeepEquals(live[key],before[key]))return true;
            }
            return false;
        }

        // Someone petting an animal shouldn't stop it from being sold. If they just healed it, it's worth more.
        internal static bool OnlyCare(JObject before,JObject live)
        {
            if(Number(live,"health")>Number(before,"health"))return false;
            foreach(var field in live.Properties())
            {
                string key=field.Name;
                if(!counts.Contains(key) && !latest.Contains(key) && !ticks.Contains(key) && !motion.Contains(key) &&
                    !JToken.DeepEquals(before[key],field.Value))return false;
            }
            return true;
        }

        static float Number(JObject animal,string key) => (float?)animal[key]??0;
    }
}
