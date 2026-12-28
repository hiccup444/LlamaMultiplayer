using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Wardrobe saves a list alongside the herd. Co-op sends the animal that changed.
    static class TraitRows
    {
        const string savedTraits = "wardrobeTraits";
        const string savedMarker = "\"" + savedTraits + "\"";
        const string keysMarker = "\"" + Coats.field + "\"";
        static FieldInfo species, rarity, packName;
        static MethodInfo fallback;

        internal static void Connect()
        {
            species = WardrobeApi.Field("Trait", "kind");
            rarity = WardrobeApi.Field("Trait", "rank");
            packName = WardrobeApi.Field("Trait", "packName");
            fallback = WardrobeApi.Method("Trait", "get_Fallback");
        }

        internal static bool Applies(int row) =>
            row == Native.herd || row == Native.shopAnimals || row == Native.shopBreeds || row == Native.townPets ||
            row == Native.pastAnimals || row == Native.wildAnimals || row == Native.boarded ||
            row == Native.requests || row == Native.breeds;

        static IEnumerable<(JToken record, int id, string name)> Entries(JObject data)
        {
            if (data["requests"] is JArray requests)
            {
                foreach (var card in requests) yield return (card, (int)card["id"], null);
            }
            else if (data["breedArray"] is JArray breeds)
            {
                foreach (var breed in breeds)
                    if ((bool?)breed["userCreated"] == true) yield return (breed, 0, (string)breed["breedName"]);
            }
            else
            {
                var herd = data["animalDict"];
                int i = 0;
                foreach (var animal in herd["values"]) yield return (animal, (int)herd["keys"][i++], null);
            }
        }

        internal static string Import(int row, string json)
        {
            if (!Applies(row) || !json.Contains(savedMarker)) return json;
            var data = JObject.Parse(json);
            if (!(data[savedTraits] is JArray saved)) return json;
            var traits = saved.ToLookup(t => ((int)t["id"], (string)t["breed"] ?? ""));
            foreach (var (record, id, name) in Entries(data))
            {
                var keys = new JArray();
                foreach (var entry in traits[(id, name ?? "")])
                {
                    string key = (string)entry["key"];
                    var trait = Coats.Find(key);
                    if (!Matches(trait, entry)) throw new InvalidOperationException($"Check the Wardrobe trait {key}.");
                    keys.Add(key);
                }
                if (keys.Count != 0) record[Coats.field] = keys;
            }
            data.Remove(savedTraits);
            return Native.Compact(data);
        }

        static bool Matches(object trait, JToken entry) =>
            Convert.ToInt32(species.GetValue(trait)) == (int)entry["species"] &&
            Coats.Part(trait) == (string)entry["part"];

        static JObject Entry(string key, int id, string breed)
        {
            var trait = Coats.Find(key);
            return new JObject {
                ["id"] = id, ["breed"] = breed, ["pack"] = (string)packName.GetValue(trait), ["key"] = key,
                ["species"] = Convert.ToInt32(species.GetValue(trait)), ["part"] = Coats.Part(trait),
                ["rarity"] = Convert.ToInt32(rarity.GetValue(trait)),
                ["tint"] = (string)fallback.Invoke(trait, null)
            };
        }

        internal static string ForGame(int row, string json)
        {
            if (!Applies(row) || !json.Contains(keysMarker)) return json;
            var data = JObject.Parse(json);
            var saved = new JArray();
            foreach (var (record, id, name) in Entries(data))
            {
                if (!(record[Coats.field] is JArray keys)) continue;
                foreach (string key in keys) saved.Add(Entry(key, id, name));
                ((JObject)record).Remove(Coats.field);
            }
            if (saved.Count != 0) data[savedTraits] = saved;
            return Native.Compact(data);
        }

        internal static void Check(Farm farm)
        {
            foreach (int row in farm.shared.Keys.Where(Applies).ToArray())
            {
                string json = Import(row, farm.shared[row]);
                if (json.Contains(keysMarker))
                    foreach (var entry in Entries(JObject.Parse(json)))
                        if (entry.record[Coats.field] is JArray keys)
                            foreach (string key in keys) Coats.Find(key);
                farm.shared[row] = json;
            }
        }
    }
}
