using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Two people can be working on the same planter, or different animals.
    internal static class EntryEdits
    {
        static bool IsHerd(int row) => Herd.Tracks(row) || row==Native.townPets || row==Native.pastAnimals ||
            row==Native.shopAnimals || row==Native.shopBreeds || row==Native.boarded;

        static string Map(int row)
        {
            switch(row)
            {
                case Native.items:return "itemStateDictionary";
                case Native.boxes:return "plantBoxDictionary";
                case Native.chests:return "storageDictionary";
                case Native.water:case Native.feed:return "binStatuses";
                default:return null;
            }
        }

        static Dictionary<string,JToken> Entries(JObject data,int row)
        {
            var map=data[Map(row)];
            var keys=(JArray)map["_keys"];
            var values=(JArray)map["_values"];
            if(keys.Count!=values.Count)throw new FormatException("Missing farm records.");
            var result=new Dictionary<string,JToken>();
            for(int i=0;i<keys.Count;i++)result.Add((string)keys[i],values[i]);
            return result;
        }

        internal static string Changes(int row,string before,string after)
        {
            if(IsHerd(row))
            {
                var animals=HerdRecords.Read(before).ChangesTo(HerdRecords.Read(after));
                // These only gain and lose animals. The host looks after the rest.
                if(!Herd.Tracks(row))
                    foreach(var pet in animals.Properties().Where(p=>p.Name=="types" || p.Value[0].Type!=JTokenType.Null && p.Value[1].Type!=JTokenType.Null).ToList())pet.Remove();
                return animals.Count==0 ? null : Native.Compact(animals);
            }
            var a=JObject.Parse(Native.Portable(before));
            var b=JObject.Parse(Native.Portable(after));
            var old=Entries(a,row);
            var next=Entries(b,row);
            var edits=new JObject();
            foreach(string id in old.Keys.Union(next.Keys))
            {
                old.TryGetValue(id,out var first);
                next.TryGetValue(id,out var last);
                if(!JToken.DeepEquals(first,last))edits[id]=new JArray(first,last);
            }
            return edits.Count==0?null:Native.Compact(edits);
        }

        // Slots are indivisible. Clearing a plant shouldn't clear its replacement.
        internal static bool Merge(int row,JObject current,JObject before,JObject after)
        {
            foreach(var field in after.Properties())
            {
                string key=field.Name;
                var was=before[key];
                if(JToken.DeepEquals(was,field.Value))continue;
                if(row==Native.boxes && key=="slots")
                {
                    for(int i=0;i<PlantBoxState.SlotCount;i++)
                    {
                        if(JToken.DeepEquals(was[i],field.Value[i]))continue;
                        if(!JToken.DeepEquals(current[key][i],was[i]))return false;
                        current[key][i]=field.Value[i];
                    }
                    continue;
                }
                if(!JToken.DeepEquals(current[key],was))
                {
                    if(key=="wateredToday" && JToken.DeepEquals(current[key],field.Value))continue;
                    return false;
                }
                current[key]=field.Value;
            }
            return true;
        }

        static bool Untouched(int row,JToken entry) =>
            row==Native.chests && entry["items"] is JArray contents && contents.Count==0 ||
            row==Native.boxes && entry["slots"].All(slot=>string.IsNullOrEmpty((string)slot["seedId"])) ||
            row==Native.items && (int?)entry["pickableItemState"]==0 && (int?)entry["lastPickedDay"]==0;

        // Whether some of these records were made on another PC first.
        internal static bool MadeTwice(int row,string snapshot,string changes)
        {
            var entries=Entries(JObject.Parse(Native.Portable(snapshot)),row);
            return JObject.Parse(changes).Properties().Any(e=>e.Value[0].Type==JTokenType.Null && entries.ContainsKey(e.Name));
        }

        // Loading a farm makes records for new furniture. Leave out the ones the host doesn't have, so they still get sent.
        internal static string Without(int row,string loaded,string received)
        {
            var known=Entries(JObject.Parse(received),row);
            var data=JObject.Parse(Native.Portable(loaded));
            var entries=Entries(data,row);
            var made=entries.Keys.Where(id=>!known.ContainsKey(id)).ToList();
            if(made.Count==0)return loaded;
            foreach(var id in made)entries.Remove(id);
            return Fill(data,row,entries);
        }

        static string Fill(JObject data,int row,Dictionary<string,JToken> entries)
        {
            var map=data[Map(row)];
            map["_keys"]=new JArray(entries.Keys);
            map["_keyValues"]=new JArray(entries.Keys);
            map["_values"]=new JArray(entries.Values);
            return Native.Compact(data);
        }

        internal static string Apply(int row,string snapshot,string changes)
        {
            if(IsHerd(row))return HerdRecords.Read(snapshot).With(JObject.Parse(changes))?.ToString();
            var data=JObject.Parse(Native.Portable(snapshot));
            var entries=Entries(data,row);
            foreach(var edit in JObject.Parse(changes).Properties())
            {
                string id=edit.Name;
                var first=edit.Value[0];
                var next=edit.Value[1];
                // It can grow back on a PC that hasn't heard it was just picked.
                if(row==Native.items && entries.TryGetValue(id,out var plant) &&
                    next is JObject item && (int?)item["pickableItemState"]==(int)PickableItemState.Blossomed &&
                    (JToken.DeepEquals(plant,next) || first is JObject ripe && !JToken.DeepEquals(plant["lastPickedDay"],ripe["lastPickedDay"])))continue;
                if(!entries.TryGetValue(id,out var live))
                {
                    if(first.Type!=JTokenType.Null || next.Type==JTokenType.Null)return null;
                    entries.Add(id,next);
                }
                else if(next.Type==JTokenType.Null)
                {
                    if(!JToken.DeepEquals(first,live))return null;
                    entries.Remove(id);
                }
                else if(first.Type==JTokenType.Null)
                {
                    // Two players opening an empty chest, seeing a new planter or walking up to the same furniture both create its record.
                    // Someone may have used it already, or it may have rained on one of them.
                    if(row==Native.boxes?!Untouched(row,next):!JToken.DeepEquals(live,next) || !Untouched(row,next))return null;
                }
                else if(!Merge(row,(JObject)live,(JObject)first,(JObject)next))return null;
            }
            return Fill(data,row,entries);
        }
    }
}
