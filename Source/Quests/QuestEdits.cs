using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    static class QuestEdits
    {
        static JArray List(int row,JObject state) => (JArray)state[row==Native.jobs?"curQuests":row==Native.requests?"requests":"status"];

        static Dictionary<string,JObject> Index(JArray list)
        {
            var result=new Dictionary<string,JObject>();
            // SweetieFarm occurs twice. The game reads and sets the first one.
            foreach(JObject entry in list)
            {
                string id=(string)entry["id"];
                if(id!=null && !result.ContainsKey(id))result.Add(id,entry);
            }
            return result;
        }

        internal static string Changes(int row,string before,string after)
        {
            var a=Index(List(row,JObject.Parse(before)));
            var b=Index(List(row,JObject.Parse(after)));
            var changes=new JObject();
            foreach(var id in b.Keys.Union(a.Keys))
            {
                a.TryGetValue(id,out var first);
                b.TryGetValue(id,out var next);
                if(!JToken.DeepEquals(first,next))changes[id]=new JArray(first,next);
            }
            return changes.Count==0?null:Native.Compact(changes);
        }

        internal const string letterCue="mailEvt."; // sends a letter the first time something happens

        // Whether someone else already made one of these changes.
        internal static bool AnyDone(int row,string snapshot,string edits)
        {
            var current=Index(List(row,JObject.Parse(snapshot)));
            foreach(var change in JObject.Parse(edits).Properties())
                if(!change.Name.StartsWith(letterCue,StringComparison.Ordinal) && change.Value[1] is JObject next && current.TryGetValue(change.Name,out var live) && JToken.DeepEquals(live,next))return true;
            return false;
        }

        internal static string Apply(int row,string snapshot,string edits)
        {
            var data=JObject.Parse(snapshot);
            var list=List(row,data);
            var current=Index(list);
            var insert=0;
            foreach(var change in JObject.Parse(edits).Properties())
            {
                current.TryGetValue(change.Name,out var live);
                var before=change.Value[0] as JObject;
                var next=change.Value[1] as JObject;
                if(next!=null && (string)next["id"]!=change.Name)return null;
                if(live==null)
                {
                    if(before!=null || next==null)return null;
                    if(row==Native.jobs)
                    {
                        if(!(bool)next["storyline"])return null;
                        list.Insert(insert++,next);
                    }
                    else if(row==Native.requests)
                    {
                        if(list.Any(card=>(int)card["charId"]==(int)next["charId"]))return null;
                        list.Insert(insert++,next);
                    }
                    else list.Add(next);
                    continue;
                }
                if(row==Native.jobs && (bool)live["redeemed"] && next!=null)
                {
                    if(before==null || !(bool)before["redeemed"] || !(bool)next["redeemed"])return null;
                }
                if(JToken.DeepEquals(live,next))continue;
                if(!JToken.DeepEquals(live,before))return null;
                if(next==null)live.Remove();
                else live.Replace(next);
            }
            return Native.Compact(data);
        }
    }
}
