using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Pattern=Animal.StringAndAnimalColor;

namespace LlamaCoop
{
    static class Coats
    {
        internal const string field="wardrobeKeys";
        const string marker="\""+field+"\":";
        static Func<Pattern,object[]> read;
        static Action<Pattern> clear;
        static MethodInfo set;
        static FieldInfo key,part;
        static readonly ConditionalWeakTable<object[],string> known=new ConditionalWeakTable<object[],string>();

        internal static void Connect()
        {
            read=WardrobeApi.Call<Func<Pattern,object[]>>("Genes","Get");
            clear=WardrobeApi.Call<Action<Pattern>>("Genes","Clear");
            set=WardrobeApi.Method("Genes","Set");
            key=WardrobeApi.Field("Trait","key");
            part=WardrobeApi.Field("Trait","part");
        }

        // Wardrobe replaces the array whenever it changes a pattern.
        internal static string Keys(Pattern pattern)
        {
            if(!WardrobeApi.Animals || pattern==null)return null;
            var traits=read(pattern);
            if(traits.Length==0)return null;
            if(known.TryGetValue(traits,out var keys))return keys;
            keys=Wire.Json(Array.ConvertAll(traits,t=>(string)key.GetValue(t)));
            known.Add(traits,keys);
            return keys;
        }

        internal static string Write(string json,string keys) =>
            keys==null?json:json.Substring(0,json.Length-1)+","+marker+keys+"}";

        internal static string Capture(Animals herd,string json)
        {
            if(!WardrobeApi.Animals)return json;
            Dictionary<int,string> edits=null;
            HerdRecords records=null;
            foreach(var pair in herd.animalDict)
            {
                string keys=Keys(pair.Value?.coloring);
                if(keys==null)continue;
                records??=HerdRecords.Read(json);
                (edits??=new Dictionary<int,string>())[pair.Key]=Write(records[pair.Key],keys);
            }
            return edits==null?json:records.With(edits,new List<int>()).ToString();
        }

        internal static object Find(string key)
        {
            if(!string.IsNullOrEmpty(key) && WardrobeApi.traits?[key] is object trait)return trait;
            throw new InvalidOperationException($"This farm needs the Wardrobe trait {key}.");
        }

        internal static string Part(object trait) => (string)part.GetValue(trait);

        // The parents can pass down the same traits in a different order.
        internal static bool SameBreed(JToken a,JToken b)
        {
            var left=a[field] as JArray;
            var right=b[field] as JArray;
            if((left?.Count??0)!=(right?.Count??0))return false;
            if(left==null || left.Count==0)return JToken.DeepEquals(a["coloring"],b["coloring"]);
            if(!new HashSet<string>(left.Values<string>()).SetEquals(right.Values<string>()))return false;

            // Wardrobe replaces the color underneath a trait when checking a breed.
            var first=(JObject)a["coloring"].DeepClone();
            var second=(JObject)b["coloring"].DeepClone();
            foreach(string name in left)
            {
                string covered = Part(Find(name));
                if(string.IsNullOrEmpty(covered))continue;
                first.Remove(covered);
                second.Remove(covered);
            }
            return JToken.DeepEquals(first,second);
        }

        internal static void Restore(Pattern pattern,JToken list)
        {
            if(pattern==null)return;
            if(list==null || !list.HasValues)
            {
                if(Keys(pattern)!=null)clear(pattern);
                return;
            }
            var traits=Array.CreateInstance(key.DeclaringType,list.Count());
            int i=0;
            foreach(string name in list)traits.SetValue(Find(name),i++);
            set.Invoke(null,new object[]{pattern,traits});
        }

        internal static void Read(string json,Animal animal)
        {
            JsonUtility.FromJsonOverwrite(json,animal);
            if(!WardrobeApi.Animals)return;
            JToken names=json.IndexOf(marker,StringComparison.Ordinal)<0?null:JObject.Parse(json)[field];
            Restore(animal.coloring,names);
        }

        internal static void Redraw(Animal animal)
        {
            var actors=SceneLookup.One<SpawnAnimal>()?.animalGameObject;
            if(!actors)return;
            foreach(var go in actors.list)
                if(go && go.TryGetComponent(out GenericAnimal actor) && actor.animalTrait==animal)
                    actor.createAnimal(animal);
        }

        internal static string Add(string json,object state)
        {
            if(!WardrobeApi.Animals)return json;
            if(state is Animals herd)return Capture(herd,json);
            JObject row=null;
            void Save(string name,int index,Pattern pattern)
            {
                var list=Keys(pattern);
                if(list!=null)(row??=JObject.Parse(json))[name][index][field]=JArray.Parse(list);
            }
            if(state is AdoptionRequests board && board.requests!=null)
                for(int i=0;i<board.requests.Length;i++)Save("requests",i,board.requests[i]?.coloring);
            if(state is AnimalBreed book && book.breedArray!=null)
                for(int i=0;i<book.breedArray.Length;i++)
                    if(book.breedArray[i]?.userCreated==true)Save("breedArray",i,book.breedArray[i].coloring);
            return row==null?json:Native.Compact(row);
        }

        internal static void Cards(AdoptionRequests board,string json)
        {
            if(!WardrobeApi.Animals)return;
            var entries=json.Contains(marker)?JObject.Parse(json)["requests"]:null;
            for(int i=0;i<board.requests.Length;i++)
                Restore(board.requests[i]?.coloring,entries?[i]?[field]);
        }

        internal static void Breeds(AnimalBreed book,string json)
        {
            if(!WardrobeApi.Animals)return;
            var entries=json.Contains(marker)?JObject.Parse(json)["breedArray"]:null;
            for(int i=0;i<book.breedArray.Length;i++)
            {
                var breed=book.breedArray[i];
                if(!breed.userCreated)continue;
                Restore(breed.coloring,entries?[i]?[field]);
                breed.exampleColoring=breed.coloring.Clone();
            }
        }
    }
}
