using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LlamaCoop
{
    // The game keeps these with each save slot on this PC. A co-op farm carries its own, and guests play by them.
    [HarmonyPatch]
    static class FarmRules
    {
        static readonly string[] names={"ChillEconomy","EasierLlama","GuaranteeLlama","SmallerMazes","MoreStars"};

        internal static Dictionary<string,string> Read(int slot)
        {
            var rules=new Dictionary<string,string>();
            var settings=GameWideSettings.current;
            if(settings)foreach(string name in names)rules[name]=settings.GetPlayerPreferences(name+"."+slot);
            return rules;
        }

        // The game reloads its settings after we pick the farm. All farms use the same temporary slot.
        static readonly Dictionary<string,string> keys=names.ToDictionary(name=>name+"."+Native.slot);

        static Dictionary<string,string> ForHost(string key,out string name)
        {
            return keys.TryGetValue(key,out name) && Plugin.Current?.Hosting==true?Plugin.Current.farm?.rules:null;
        }

        [HarmonyPatch(typeof(GameWideSettings),nameof(GameWideSettings.GetPlayerPreferences)),HarmonyPrefix]
        static bool Get(string key,ref string __result)
        {
            var rules=ForHost(key,out var name);
            if(rules==null)return true;
            __result=rules.TryGetValue(name,out var value)?value:"";
            return false;
        }

        [HarmonyPatch(typeof(GameWideSettings),nameof(GameWideSettings.SavePlayerPreferences)),HarmonyPrefix]
        static bool Set(string key,string value)
        {
            var rules=ForHost(key,out var name);
            if(rules==null)return true;
            rules[name]=value;
            return false;
        }

        internal static bool On(Dictionary<string,string> rules,string name) => rules.TryGetValue(name,out var value) && value=="1";
    }

    internal sealed partial class Session
    {
        internal EconomyMode economy;
        internal bool noManure;

        void LoadRules()
        {
            if(farm.rules==null)farm.rules=FarmRules.Read(Native.slot);
            MazeRules(farm.rules);
            noManure=GameWideSettings.NoManure;
            farm.rules.TryGetValue("ChillEconomy",out var mode);
            economy=mode=="1"?EconomyMode.Chill:mode=="2"?EconomyMode.Challenging:EconomyMode.Classic;
        }

        void MazeRules(Dictionary<string,string> rules)
        {
            smallMaze=FarmRules.On(rules,"SmallerMazes");
            extraStars=FarmRules.On(rules,"MoreStars");
            easierLlama=FarmRules.On(rules,"EasierLlama");
            sureLlama=FarmRules.On(rules,"GuaranteeLlama");
        }

        // The host can change these while everyone's playing.
        void CheckRules()
        {
            var settings=GameWideSettings.current;
            if(!settings)return;
            int before=MazeFlags;
            // Everyone builds the same floor from these, so a group keeps the ones it started with.
            if(GroupFloor<0)MazeRules(farm.rules);
            economy=settings.economy;
            if(settings.noManure && !noManure)forage.ClearManure();
            noManure=settings.noManure;
            if(MazeFlags!=before)SendMaze();
        }
    }

    [HarmonyPatch(typeof(GameWideSettings),"economy",MethodType.Getter)]
    static class HostEconomy
    {
        static void Postfix(ref EconomyMode __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && !s.Hosting)__result=s.economy;
        }
    }

    [HarmonyPatch(typeof(GameWideSettings),"NoManure",MethodType.Getter)]
    static class HostManure
    {
        static void Postfix(ref bool __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && !s.Hosting)__result=s.noManure;
        }
    }

    // This goes with the PC and not the save, so a guest still changes it for their own farms.
    [HarmonyPatch(typeof(AccessibilityPage),"OnManureChanged")]
    static class ManureSetting
    {
        static void Postfix(int v)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && !s.Hosting && v==1!=s.noManure)s.plugin.Note("The host picks this for the shared farm.");
        }
    }

    // CheckRules clears it for everyone.
    [HarmonyPatch(typeof(SpawnObject),"ClearManure")]
    static class SharedManure
    {
        static bool Prefix() => Plugin.Current?.running!=true;
    }

    [HarmonyPatch(typeof(GameWideSettings),"economy",MethodType.Setter)]
    static class EconomySetting
    {
        static bool Prefix(EconomyMode value)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || s.Hosting)return true;
            if(value!=s.economy)s.plugin.Note("The host picks the economy for this farm.");
            return false;
        }
    }
}
