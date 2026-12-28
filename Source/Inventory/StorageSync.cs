using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(StorageContents),"SaveFrom")]
    static class Chests
    {
        static readonly System.Reflection.FieldInfo current=AccessTools.Field(typeof(Storage),"currentChestId");
        static void Postfix() => Plugin.Current?.Touch(Native.chests);

        internal static void Refresh(StorageContents contents)
        {
            var menu=SceneLookup.One<Storage>();
            if(!menu || menu.storageContents!=contents || !menu.isActiveAndEnabled)return;
            var id=current?.GetValue(menu) as string;
            if(string.IsNullOrEmpty(id) || !contents.storageDictionary.ContainsKey(id))return;
            contents.LoadInto(id,menu.storage);
            menu.ReloadStorage();
        }
    }

    [HarmonyPatch(typeof(WaterBin),"UpdatePosition")]
    static class BarnBins
    {
        static readonly System.Reflection.FieldInfo home=AccessTools.Field(typeof(WaterBin),"home");
        static void Postfix(WaterBin __instance)
        {
            Plugin.Current?.Touch(__instance.isWaterBin?Native.water:Native.feed);
        }

        internal static void Refresh(BinStatuses bins)
        {
            foreach(var bin in Object.FindObjectsByType<WaterBin>(FindObjectsSortMode.None))
            {
                if(bin.binStatuses!=bins || bin.binStatus==null)continue;
                var name=home?.GetValue(bin) as string;
                if(string.IsNullOrEmpty(name) || !bins.binStatuses.TryGetValue(name,out var status))continue;
                bin.binStatus=status;
                bin.UpdatePosition();
            }
        }
    }
}
