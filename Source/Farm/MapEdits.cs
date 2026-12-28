using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Buildings keep their id when moved. Trees and grass stay on one square.
    static class MapEdits
    {
        // How far a new barn is from one already there, in map squares. The game never lets two get this close.
        const float side=7.5f,above=1.5f,below=2;

        internal static bool Overlap(float x,float y) => System.Math.Abs(x)<side && y>-below && y<above;

        // Two people can pick the same place or name before hearing about each other. Animals find their barn by name.
        static bool Taken(Dictionary<string,JToken> records,JToken before,JToken building)
        {
            bool fresh=before.Type==JTokenType.Null;
            var at=building["itemPosition"];
            string name=(string)building["buildingName"];
            bool moved=fresh || !JToken.DeepEquals(before["itemPosition"],at);
            bool named=!string.IsNullOrEmpty(name) && (fresh || (string)before["buildingName"]!=name);
            foreach(var other in records.Values)
            {
                if((int)other["buildingId"]==(int)building["buildingId"])continue;
                var spot=other["itemPosition"];
                if(moved && Overlap((float)at["x"]-(float)spot["x"],(float)at["y"]-(float)spot["y"]) ||
                    named && (string)other["buildingName"]==name)return true;
            }
            return false;
        }

        static Dictionary<string,JToken> Read(int row,JObject data)
        {
            var records=new Dictionary<string,JToken>();
            if(row==Native.buildings)
            {
                foreach(var building in data["buildings"])
                    records.Add((string)building["buildingId"],building);
                return records;
            }
            var trees=row==Native.trees;
            var map=trees?data["treeStateDictionary"]:data;
            var keys=(JArray)map[trees?"_keys":"vectors"];
            var values=(JArray)map[trees?"_values":"metadata"];
            for(int i=0;i<keys.Count;i++)
                records[Native.Compact(keys[i])]=i<values.Count?values[i]:"";
            return records;
        }

        // The game numbers a new barn by how many there are, so two started together share an id.
        static string Renumber(Dictionary<string,JToken> records,JToken barn)
        {
            int next=records.Count;
            while(records.ContainsKey(next.ToString()))next++;
            barn["buildingId"]=next;
            return next.ToString();
        }

        internal static string Changes(int row,string before,string after)
        {
            var old=Read(row,JObject.Parse(before));
            var now=Read(row,JObject.Parse(after));
            var edits=new JObject();
            foreach(string id in old.Keys.Union(now.Keys))
            {
                old.TryGetValue(id,out var a);
                now.TryGetValue(id,out var b);
                if(!JToken.DeepEquals(a,b))edits[id]=new JArray(a,b);
            }
            return edits.Count==0?null:Native.Compact(edits);
        }

        // Cut and planted squares are two lists. A square in both looks different after a reload.
        internal static bool Clash(string edits,string other)
        {
            var taken=Read(Native.grass,JObject.Parse(other));
            foreach(var edit in JObject.Parse(edits).Properties())
                if(edit.Value[1].Type!=JTokenType.Null && taken.ContainsKey(edit.Name))return true;
            return false;
        }

        internal static string Apply(int row,string snapshot,string edits)
        {
            var data=JObject.Parse(snapshot);
            var records=Read(row,data);
            foreach(var edit in JObject.Parse(edits).Properties())
            {
                var before=edit.Value[0];
                var after=edit.Value[1];
                if(records.TryGetValue(edit.Name,out var current))
                {
                    if(!JToken.DeepEquals(before,current))
                    {
                        if(row==Native.buildings && before.Type==JTokenType.Null)
                        {
                            string id=Renumber(records,after);
                            if(Taken(records,before,after))return null;
                            records.Add(id,after);
                            continue;
                        }
                        if(row==Native.trees && before.Type!=JTokenType.Null && JToken.DeepEquals(after,current))continue;
                        return null;
                    }
                }
                else if(before.Type!=JTokenType.Null)return null;
                if(after.Type==JTokenType.Null)records.Remove(edit.Name);
                else
                {
                    if(row==Native.buildings && ((string)after["buildingId"]!=edit.Name || Taken(records,before,after)))return null;
                    records[edit.Name]=after;
                }
            }
            if(row==Native.buildings)data["buildings"]=new JArray(records.Values);
            else
            {
                var keys=new JArray(records.Keys.Select(JObject.Parse));
                if(row==Native.trees)
                {
                    var map=data["treeStateDictionary"];
                    map["_keys"]=keys;
                    map["_keyValues"]=keys.DeepClone();
                    map["_values"]=new JArray(records.Values);
                }
                else
                {
                    data["vectors"]=keys;
                    data["metadata"]=new JArray(records.Values);
                }
            }
            return Native.Compact(data);
        }
    }
}
