using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // Breeds only get discovered. Two people can each find one, or both find the same one.
    static class BreedEdits
    {
        const string list="breedArray";

        static JToken Named(JObject breeds,string name) => breeds[list].FirstOrDefault(b=>(string)b["breedName"]==name);

        internal static string Changes(int row,string before,string after)
        {
            var old=JObject.Parse(before);
            var edits=new JObject();
            foreach(var breed in JObject.Parse(after)[list])
            {
                string name=(string)breed["breedName"];
                if(!JToken.DeepEquals(Named(old,name),breed))edits[name]=breed;
            }
            return edits.Count==0?null:Native.Compact(edits);
        }

        internal static string Apply(int row,string snapshot,string changes)
        {
            var breeds=JObject.Parse(snapshot);
            foreach(var edit in JObject.Parse(changes).Properties())
            {
                var live=Named(breeds,edit.Name);
                bool registered=(bool?)edit.Value["userCreated"]==true;
                if(live==null)
                {
                    if(registered && breeds[list].Any(b=>string.Equals((string)b["breedName"],edit.Name,StringComparison.OrdinalIgnoreCase)))return null;
                    // Two people can register the same colors, or both use the last free slot.
                    var made=breeds[list].Where(b=>(bool?)b["userCreated"]==true).ToList();
                    if(registered && (made.Count>=AnimalBreed.MaxUserBreeds || made.Any(b=>Coats.SameBreed(b,edit.Value))))return null;
                    ((JArray)breeds[list]).Add(edit.Value);
                }
                else if(registered && !Coats.SameBreed(live,edit.Value))return null;
                else if(!(bool)live["unlocked"])live.Replace(edit.Value);
            }
            return Native.Compact(breeds);
        }

        // The game saves each breed twice, and trusts the second copy when an area loads.
        internal static void Load(AnimalBreed breeds,string json)
        {
            // Loading writes over the breeds that are already there, and one just registered shares its colors with a live animal.
            breeds.breedDictionary=new AnimalBreed.DictionaryOfBreed();
            breeds.breedArray=Array.Empty<AnimalBreed.Breed>();
            JsonUtility.FromJsonOverwrite(json,breeds);
            foreach(var breed in breeds.breedArray)
            {
                if(breed.unlocked || !breeds.breedDictionary.TryGetValue(breed.breedName,out var twin) || !twin.unlocked)continue;
                breed.unlocked=true;
                breed.exampleColoring=twin.exampleColoring;
            }
            Coats.Breeds(breeds,json);
            breeds.updateBreedDictionary();
            breeds.ApplyLocaleToAll();
        }
    }
}
