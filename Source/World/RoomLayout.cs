using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // The game only redraws a house or barn for the person who papered or upgraded it.
    static class RoomLayout
    {
        static readonly AccessTools.FieldRef<PlayerHouseAreas,List<GameObject>> house=AccessTools.FieldRefAccess<PlayerHouseAreas,List<GameObject>>("areas");
        static readonly AccessTools.FieldRef<BarnAreas,List<GameObject>> barn=AccessTools.FieldRefAccess<BarnAreas,List<GameObject>>("areas");
        static readonly AccessTools.FieldRef<WaterBin,string> home=AccessTools.FieldRefAccess<WaterBin,string>("home");
        static readonly AccessTools.FieldRef<WaterBin,string> upgrade=AccessTools.FieldRefAccess<WaterBin,string>("upgradeId");

        static readonly AccessTools.FieldRef<DinnerBell,string> bellHome=AccessTools.FieldRefAccess<DinnerBell,string>("homeName");

        internal static void Redraw(int size)
        {
            var rooms=Object.FindFirstObjectByType<PlayerHouseAreas>();
            if(rooms)
            {
                Only(house(rooms),size);
                rooms.UpdateArea();
                return;
            }
            var stalls=Object.FindFirstObjectByType<BarnAreas>();
            if(!stalls)return;
            Only(barn(stalls),size);
            stalls.UpdateArea();
            SceneLookup.One<CentralController>()?.ScanMap();
        }

        static void Only(List<GameObject> sizes,int size)
        {
            for(int i=0;i<sizes.Count;i++)if(i!=size)sizes[i].SetActive(false);
        }

        // An upgrade flag that doesn't exist counts as upgraded. The real one may be later in the same change.
        static IEnumerator Register(WaterBin bin)
        {
            yield return null;
            if(bin)AccessTools.Method(typeof(WaterBin),"RegisterUpgradeStatus").Invoke(bin,null);
        }

        // Bins look their barn up by name once, when the room loads.
        internal static void Renamed(string name)
        {
            foreach(var bin in Object.FindObjectsByType<WaterBin>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                if(string.IsNullOrEmpty(home(bin)))continue;
                home(bin)=name;
                upgrade(bin)=(bin.isWaterBin?"binUpgradeWater_":"binUpgradeFood_")+name;
                Plugin.Current.plugin.StartCoroutine(Register(bin));
            }
            foreach(var bell in Object.FindObjectsByType<DinnerBell>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(!string.IsNullOrEmpty(bellHome(bell)))bellHome(bell)=name;
        }
    }
}
