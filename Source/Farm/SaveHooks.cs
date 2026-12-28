using System;
using System.Threading.Tasks;
using HarmonyLib;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(PlatformManager),"LoadFile")]
    static class CoopLoad
    {
        static bool Prefix(string fileName,ref Task<LoadData> __result)
        {
            var s=Plugin.Current;
            if(s==null || fileName!=Native.slot+"_save.dat") return true;
            __result=Task.FromResult(new LoadData{LoadResult=LoadResult.Success,Data=s.load});
            return false;
        }
    }

    [HarmonyPatch(typeof(PlatformManager),"SaveFile")]
    static class CoopSave
    {
        static bool Prefix(string fileName,string data,ref Task<SaveResult> __result)
        {
            var s=Plugin.Current;
            if(fileName!=Native.slot+"_save.dat")return true;
            if(fileName=="gameWideSettings.dat") return true;
            if(s!=null && fileName==Native.slot+"_save.dat") s.Save(data);
            __result=Task.FromResult(SaveResult.Success);
            return false;
        }
    }

    [HarmonyPatch(typeof(SettingsMenu),"Save")]
    static class SaveRequest
    {
        static readonly Func<SettingsMenu,bool> allowed=AccessTools.MethodDelegate<Func<SettingsMenu,bool>>(
            AccessTools.Method(typeof(SettingsMenu),"SaveAllowed"));

        static readonly AccessTools.FieldRef<SettingsMenu,CanvasController> canvas=
            AccessTools.FieldRefAccess<SettingsMenu,CanvasController>("CanvasController");

        internal static bool Allowed(SettingsMenu menu,Session session)
        {
            if(!menu)return false;
            // F7 works before Settings has opened for the first time.
            if(!canvas(menu))canvas(menu)=session.GameMenu;
            return canvas(menu) && allowed(menu);
        }

        static bool Prefix(SettingsMenu __instance,bool alert)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || !alert)return true;
            if(!Allowed(__instance,s))return true;
            __instance.Close(default);
            s.receipts.RequestSave(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(AccountListCreator),"selectGame")]
    static class SlotGuard
    {
        internal static SoloMenu solo;

        // Let Wardrobe check the slot we're actually going to load.
        [HarmonyPriority(Priority.First)]
        static bool Prefix(AccountListCreator __instance,int i,float ___swallowUntil)
        {
            if(Plugin.Current!=null)return i==Native.slot;
            return solo==null || solo.Select(__instance,i,___swallowUntil);
        }
    }

    [HarmonyPatch(typeof(AccountManager),"SaveAccounts")]
    static class SoloAccounts
    {
        static bool Prefix()=>Plugin.Current==null;
    }
}
