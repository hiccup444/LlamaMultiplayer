using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    static class LayoutEdits
    {
        static string Map(int row)=>row==Native.ponds?"sceneToPlacedPonds":"sceneToPlacedItems";
        static string List(int row)=>row==Native.ponds?"placedPonds":"placedItems";

        // A path and a fence can share a cell. Keep stacked decorations together.
        static (float,float,string) Spot(int row,JToken piece)
        {
            var at=piece[row==Native.ponds?"position":"itemPosition"];
            return ((float)at["x"],(float)at["y"],row==Native.tiles?(string)piece["metadata"]:"");
        }

        static Dictionary<string,JArray> Rooms(int row,JObject data)
        {
            var map=data[Map(row)];
            var rooms=new Dictionary<string,JArray>();
            int i=0;
            foreach(string name in map["keys"].Values<string>())
                rooms.Add(name,(JArray)map["values"][i++][List(row)]);
            return rooms;
        }

        internal static string Changes(int row,string before,string after)
        {
            var old=Rooms(row,JObject.Parse(before));
            var now=Rooms(row,JObject.Parse(after));
            var edits=new JArray();
            foreach(string area in old.Keys.Union(now.Keys))
            {
                var a=old.TryGetValue(area,out var first)?first:new JArray();
                var b=now.TryGetValue(area,out var last)?last:new JArray();
                if(JToken.DeepEquals(a,b))continue;
                var from=a.ToLookup(p=>Spot(row,p));
                var to=b.ToLookup(p=>Spot(row,p));
                foreach(var key in from.Select(g=>g.Key).Union(to.Select(g=>g.Key)))
                {
                    if(from[key].SequenceEqual(to[key],JToken.EqualityComparer))continue;
                    edits.Add(new JArray(area,new JArray(from[key]),new JArray(to[key])));
                }
            }
            return edits.Count==0?null:Native.Compact(edits);
        }

        internal static string Apply(int row,string snapshot,string changes)
        {
            var data=JObject.Parse(snapshot);
            var rooms=Rooms(row,data);
            foreach(var group in JArray.Parse(changes).GroupBy(e=>(string)e[0]))
            {
                if(!rooms.TryGetValue(group.Key,out var pieces))rooms[group.Key]=pieces=new JArray();
                var spots=pieces.ToLookup(p=>Spot(row,p));
                var seen=new HashSet<(float,float,string)>();
                foreach(var edit in group)
                {
                    var before=(JArray)edit[1];
                    var after=(JArray)edit[2];
                    var key=Spot(row,before.First??after.First);
                    if(!seen.Add(key) || !spots[key].SequenceEqual(before,JToken.EqualityComparer) ||
                        after.Any(p=>Spot(row,p)!=key))return null;
                    foreach(var piece in spots[key])piece.Remove();
                    foreach(var piece in after)pieces.Add(piece);
                }
                // Fish remember their pond by name.
                if(row==Native.ponds && pieces.Select(p=>(string)p["name"]).Distinct().Count()!=pieces.Count)return null;
                if(pieces.Count==0)rooms.Remove(group.Key);
            }
            var map=data[Map(row)];
            map["keys"]=new JArray(rooms.Keys);
            map["values"]=new JArray(rooms.Values.Select(p=>new JObject{[List(row)]=p}));
            return Native.Compact(data);
        }
    }
}
