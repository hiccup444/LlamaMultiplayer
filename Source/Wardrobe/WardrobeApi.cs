using System;
using System.Collections;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using Kind = System.Type;

namespace LlamaCoop
{
    static class WardrobeApi
    {
        internal const string id = "sniccup.llama.wardrobe";
        static Assembly assembly;
        static MethodInfo encounterBudget, requestBudget;
        static string version, problem;
        internal static Kind Class(string name) => assembly.GetType("Sniccup.Wardrobe." + name, true);
        internal static FieldInfo Field(string name, string field) =>
            AccessTools.Field(Class(name), field) ?? throw new MissingFieldException(name, field);

        internal static MethodInfo Method(string name, string method) =>
            AccessTools.Method(Class(name), method) ?? throw new MissingMethodException(name, method);

        internal static T Call<T>(string name, string method) where T : Delegate =>
            (T)Method(name, method).CreateDelegate(typeof(T));

        internal static IDictionary pieces, traits;
        internal static bool Clothes => pieces?.Count > 0;
        internal static bool Animals => traits?.Count > 0;
        internal static bool Active => assembly != null && problem == null;

        internal static void Connect(Plugin plugin, Harmony hooks)
        {
            if (!Chainloader.PluginInfos.TryGetValue(id, out var api)) return;
            try
            {
                version = api.Metadata.Version.ToString();
                assembly = api.Instance.GetType().Assembly;
                pieces = (IDictionary)Field("Wardrobe", "pieces").GetValue(null);
                traits = (IDictionary)Field("Genes", "catalog").GetValue(null);
                if (!(bool)Field("AnimalHooks", "savesReady").GetValue(null))
                    throw new InvalidOperationException("Wardrobe couldn't load its animal save hooks.");
                Coats.Connect();
                TraitRows.Connect();
                Closet.Connect(hooks);
                VisitorsClothes.Connect();
                if (Animals && !(bool)Field("AnimalHooks", "active").GetValue(null))
                    throw new InvalidOperationException("Wardrobe couldn't start its animal hooks.");
                clear = Call<Action>("TraitOdds", "Clear");
                encounterBudget = Method("TraitOdds", "get_EncounterBudget");
                requestBudget = Method("TraitOdds", "get_RequestBudget");
                hooks.Patch(encounterBudget, postfix: new HarmonyMethod(typeof(WardrobeApi), nameof(Encounters)));
                hooks.Patch(requestBudget, postfix: new HarmonyMethod(typeof(WardrobeApi), nameof(Requests)));
                plugin.Trace($"Wardrobe API {version}. {pieces.Count} clothes, {traits.Count} traits.");
            }
            catch (Exception e)
            {
                problem = "Couldn't connect to Wardrobe API. Check BepInEx/LogOutput.log.";
                plugin.Warn("Wardrobe API", e);
            }
        }

        internal static PackList Check()
        {
            if (problem != null) throw new InvalidOperationException(problem);
            if (!Active) return null;
            var packs = PackList.Read(version);
            packs.animals = (int)encounterBudget.Invoke(null, null);
            packs.requests = (int)requestBudget.Invoke(null, null);
            return packs;
        }

        // Use the farm's odds without writing the guest's config.
        static Action clear;
        static PackList host;
        static void Encounters(ref int __result)
        {
            if (host != null) __result = host.animals;
        }
        static void Requests(ref int __result)
        {
            if (host != null) __result = host.requests;
        }

        internal static void FarmSettings(PackList packs)
        {
            if (host == packs) return;
            host = packs;
            clear?.Invoke();
        }

        internal static void Leave()
        {
            try { Closet.Leave(); }
            finally { FarmSettings(null); }
        }
    }
}
