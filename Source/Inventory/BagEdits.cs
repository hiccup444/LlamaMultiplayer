using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // An answer brings back the bag as it was when the player asked. This adds what they did while they waited.
    static class BagEdits
    {
        sealed class Stack
        {
            internal int count;
            internal List<string> pieces;
        }

        static readonly string[] hand={"currentItemId","currentitemInstanceId"};
        const string size="maxInventorySize";

        static Dictionary<string,Stack> Read(JObject bag)
        {
            var values=(JArray)bag["itemString"]["values"];
            return ((JArray)bag["itemString"]["keys"]).Select((k,i)=>(id:(string)k,row:values[i])).ToDictionary(p=>p.id,p=>new Stack{
                count=(int)p.row["count"],pieces=p.row["individualId"].Values<string>().ToList()});
        }

        internal static (int count,List<string> pieces) Held(string bag,string item) =>
            Read(JObject.Parse(bag)).TryGetValue(item,out var stack)?(stack.count,stack.pieces):(0,new List<string>());

        internal static string Changes(int row,string before,string after)
        {
            var old=JObject.Parse(before);
            var now=JObject.Parse(after);
            var had=Read(old);
            var has=Read(now);
            var items=new JObject();
            foreach(string id in had.Keys.Union(has.Keys))
            {
                var a=had.TryGetValue(id,out var x)?x:new Stack{pieces=new List<string>()};
                var b=has.TryGetValue(id,out var y)?y:new Stack{pieces=new List<string>()};
                var gained=b.pieces.Except(a.pieces).ToArray();
                var lost=a.pieces.Except(b.pieces).ToArray();
                if(a.count!=b.count || gained.Length+lost.Length>0)
                    items[id]=new JObject{["count"]=b.count-a.count,["gained"]=new JArray(gained),["lost"]=new JArray(lost)};
            }
            var edits=new JObject{["items"]=items};
            if(hand.Any(k=>(string)old[k]!=(string)now[k]))
                foreach(string key in hand)edits[key]=now[key];
            // A bigger backpack.
            if((int)old[size]!=(int)now[size])edits[size]=now[size];
            return items.Count==0 && edits.Count==1?null:Native.Compact(edits);
        }

        internal static string Apply(int row,string bag,string changes)
        {
            var result=JObject.Parse(bag);
            var edits=JObject.Parse(changes);
            var keys=(JArray)result["itemString"]["keys"];
            var values=(JArray)result["itemString"]["values"];
            foreach(var edit in ((JObject)edits["items"]).Properties())
            {
                int i=keys.ToList().FindIndex(k=>(string)k==edit.Name);
                if(i<0)
                {
                    i=keys.Count;
                    keys.Add(edit.Name);
                    values.Add(new JObject{["count"]=0,["individualId"]=new JArray()});
                }
                var lost=edit.Value["lost"].Values<string>().ToArray();
                var there=values[i]["individualId"].Values<string>().ToArray();
                // Furniture has an id for each piece. Don't count one that the host already took.
                int gone=lost.Count(p=>p!="" && !there.Contains(p));
                int count=(int)values[i]["count"]+(int)edit.Value["count"]+gone;
                var pieces=there.Where(p=>!lost.Contains(p)).Union(edit.Value["gained"].Values<string>()).ToList();
                if(pieces.Count==0)pieces.Add("");
                values[i]["individualId"]=new JArray(pieces);
                values[i]["count"]=count;
                if(count>0)continue;
                keys.RemoveAt(i);
                values.RemoveAt(i);
            }
            foreach(string key in hand)
                if(edits[key]!=null)result[key]=edits[key];
            if(edits[size]!=null)result[size]=edits[size];
            return new Backpack(Native.Compact(result)).ToString();
        }
    }
}
