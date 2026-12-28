using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // every farm uses the same temporary slot
    static class Closet
    {
        internal const string field = "wardrobeOutfit";
        static bool visiting;
        internal static FieldInfo outfit;
        internal static HashSet<string> owned;
        static FieldInfo slot, changed, revision, approved;
        // Wardrobe calls selectGame again after checking the solo slot.
        internal static bool OpeningSlot => approved?.GetValue(null) is true;
        static Action forget, refresh;
        static Func<string[]> wearing;
        static int last;
        static string saved, look;
        static object current;

        internal static void Connect(Harmony hooks)
        {
            outfit = WardrobeApi.Field("Plugin", "outfit");
            owned = (HashSet<string>)WardrobeApi.Field("Plugin", "owned").GetValue(null);
            approved = WardrobeApi.Field("TraitWarning", "approved");
            slot = WardrobeApi.Field("Plugin", "loadedSlot");
            changed = WardrobeApi.Field("Plugin", "changed");
            revision = WardrobeApi.Field("Plugin", "revision");
            forget = WardrobeApi.Call<Action>("Plugin", "Forget");
            refresh = WardrobeApi.Call<Action>("Plugin", "RefreshPlayer");
            wearing = WardrobeApi.Call<Func<string[]>>("Plugin", "Snapshot");
            foreach (string name in new[] { "Load", "Forget", "Saved" })
                hooks.Patch(WardrobeApi.Method("Plugin", name), prefix: new HarmonyMethod(typeof(Closet), nameof(UseSlot)));
            hooks.Patch(WardrobeApi.Method("TraitWarning", "Check"), prefix: new HarmonyMethod(typeof(Closet), nameof(CheckSlot)));
        }

        static bool UseSlot() => !visiting;

        static bool CheckSlot(AccountListCreator __0, int i, ref bool __result)
        {
            // HarmonyX still calls Wardrobe while we're deciding which save to open.
            if (!visiting && SlotGuard.solo?.Checking(__0) == true)
            {
                __result = false;
                return false;
            }
            // co-op checked the packs on join
            if (!visiting || i != Native.slot) return true;
            __result = true;
            return false;
        }

        internal static void Enter()
        {
            if (!WardrobeApi.Active) return;
            forget();
            visiting = true;
            slot.SetValue(null, Native.slot);
            current = null;
        }

        internal static void Leave()
        {
            if (!visiting) return;
            visiting = false;
            saved = look = null;
            current = null;
            forget();
        }

        static void Read()
        {
            int now = (int)revision.GetValue(null);
            var value = outfit.GetValue(null);
            if (now == last && current == value) return;
            current = value;
            last = now;
            var data = JObject.FromObject(value);
            saved = string.IsNullOrEmpty((string)data["owner"]) ? null : Native.Compact(data);
            string[] keys = wearing();
            look = keys.Any(k => k != null) ? Wire.Json(new { keys, dyes = data["dyes"] }) : null;
        }

        static string Add(string json, string part) =>
            part == null ? json : json.Substring(0, json.Length - 1) + ",\"" + field + "\":" + part + "}";

        internal static string Equipped(int slot) => visiting && WardrobeApi.Clothes ? wearing()[slot] : null;

        internal static string Capture(string json)
        {
            if (!visiting || !WardrobeApi.Clothes) return json;
            Read();
            return Add(json, saved);
        }

        internal static string Look(string json)
        {
            if (!visiting || !WardrobeApi.Clothes) return json;
            Read();
            return Add(json, look);
        }

        internal static string Include(string json, JToken value) =>
            value is JObject ? Add(json, Native.Compact(value)) : json;

        internal static bool HasOutfit(string json) => json != null && json.Contains("\"" + field + "\"");

        internal static JObject From(string json) =>
            HasOutfit(json) ? JObject.Parse(json)[field] as JObject : null;

        internal static void Check(Farm farm)
        {
            foreach (var farmer in farm.players.Values)
            {
                if (!farmer.personal.TryGetValue(Native.bodyParts, out var json)) continue;
                var data = From(json);
                if (data == null) continue;
                Validate(data);
            }
        }

        static bool Slots(JToken value, int count) => value is JArray slots && slots.Count == count;

        internal static void Validate(JObject data)
        {
            if (!WardrobeApi.Active) throw new InvalidOperationException("This farm needs Wardrobe API.");
            if (!(data["owned"] is JArray) || !Slots(data["items"], 4) || !Slots(data["extra"], 3) ||
                !Slots(data["dyes"], 21) || !Slots(data["original"], 4))
                throw new InvalidDataException("Couldn't read this farmer's outfit.");
            foreach (var slot in new[] { "owned", "items", "extra" })
                foreach (string key in data[slot])
                    if (!string.IsNullOrEmpty(key) && !WardrobeApi.pieces.Contains(key))
                        throw new InvalidOperationException($"This farm needs the Wardrobe item {key}.");
        }

        internal static void Arrive(string row)
        {
            if (!visiting) return;
            var data = From(row);
            if (data != null) Validate(data);
            var value = data == null ? Activator.CreateInstance(outfit.FieldType, true) : data.ToObject(outfit.FieldType);
            owned.Clear();
            if (data != null) owned.UnionWith(data["owned"].Values<string>());
            outfit.SetValue(null, value);
            slot.SetValue(null, Native.slot);
            changed.SetValue(null, false);
            revision.SetValue(null, (int)revision.GetValue(null) + 1);
            current = null;
        }

        internal static void Apply(string row)
        {
            if (!visiting || !WardrobeApi.Clothes) return;
            Read();
            if (saved == From(row)?.ToString(Formatting.None)) return;
            Arrive(row);
            refresh();
        }
    }
}
