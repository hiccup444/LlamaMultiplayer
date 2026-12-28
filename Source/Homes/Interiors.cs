using System.Collections.Generic;
using HarmonyLib;

namespace LlamaCoop
{
    // Like barns, the houses share a Unity scene but each has its own furniture.
    [HarmonyPatch(typeof(SceneController),"ActiveSceneVirtualId")]
    static class HouseNumber
    {
        static void Postfix(ref string __result)
        {
            if(__result==null && Homes.Inside>0)__result=Homes.Inside.ToString();
        }
    }

    [HarmonyPatch(typeof(PlacedBuildings),"GetBuildingEntered")]
    static class EnteredHouse
    {
        static bool Prefix(PlacedBuildings __instance,ref PlacedBuilding __result)
        {
            if(Plugin.Current==null)return true;
            int id=__instance.GetBuildingEnteredIdx();
            if(id<Homes.Id(1) || id>Homes.Id(Homes.Count))return true;
            __result=__instance.GetBuilding(id);
            return __result==null;
        }
    }

    [HarmonyPatch(typeof(SceneController),"GoHome")]
    static class ReturnHome
    {
        static void Postfix()
        {
            if(Plugin.Current?.running==true && SceneTransition.transitionInProgress)Homes.Arrive(Homes.Mine);
        }
    }

    // Mini clears the building index. We might have been visiting someone else.
    [HarmonyPatch(typeof(SceneTransition),"PlayerTransition",new[]{typeof(SceneInfo),typeof(VectorPoints),typeof(bool),typeof(bool)})]
    static class BackFromMini
    {
        static void Prefix(SceneTransition __instance,SceneInfo newScene,bool rest,out int __state)
        {
            __state=0;
            if(rest || SceneTransition.transitionInProgress || Plugin.Current?.running!=true ||
                !SceneController.ActiveSceneIsMiniGame() || !__instance.player)return;
            var room=__instance.player.lastScene;
            int slot=Homes.Parse(room);
            if(slot<=0)return;
            var to=newScene?newScene.sceneName:__instance.ResolvedDestination();
            if(to==room || to=="PlayerHouse")__state=slot;
        }

        static void Postfix(int __state)
        {
            if(__state>0 && SceneTransition.transitionInProgress)Homes.Arrive(__state);
        }
    }

    // The house exit points straight at the farmhouse, even when visiting a cottage.
    [HarmonyPatch(typeof(SceneTransition),"PlayerTransition",new[]{typeof(SceneInfo),typeof(VectorPoints),typeof(bool),typeof(bool)})]
    static class CottageExit
    {
        static void Prefix(SceneTransition __instance,SceneInfo newScene,out int __state)
        {
            __state=0;
            if(SceneTransition.transitionInProgress)return;
            var to=newScene??__instance.sceneinfo;
            if(to?.sceneName=="MainScene")__state=Homes.Inside;
        }

        static void Postfix(SceneTransition __instance,int __state)
        {
            if(__state>0 && SceneTransition.transitionInProgress)
                __instance.playerStorage.initialValue=Street.Door(__state);
        }
    }

    // Visiting a bigger house shouldn't let us propose.
    [HarmonyPatch(typeof(PlacedBuildings),"GetHouse")]
    static class MyHouse
    {
        internal static int visiting;
        static void Postfix(PlacedBuildings __instance,ref PlacedBuilding __result)
        {
            if(Plugin.Current?.started!=true)return;
            int slot=visiting>0?Homes.Inside:Homes.Mine;
            if(slot>0)__result=__instance.GetBuilding(Homes.Id(slot))??__result;
        }
    }

    [HarmonyPatch]
    static class Visiting
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PlayerHouseAreas),"UpdateArea");
            yield return AccessTools.Method(typeof(PlayerHouseAreas),"HouseArea");
        }
        static void Prefix()=>MyHouse.visiting++;
        static void Finalizer()=>MyHouse.visiting--;
    }

    [HarmonyPatch(typeof(PlacedBuildings),"GetBuildings",new[]{typeof(PlacedBuilding.Status)})]
    static class HouseUpgrades
    {
        static void Postfix(List<PlacedBuilding> __result)
        {
            if(Plugin.Current?.running!=true)return;
            int mine=Homes.Mine;
            __result.RemoveAll(b=>b.type==PlacedBuilding.Type.PlayerHouse && Homes.Slot(b)!=mine);
        }
    }

    // The street supplies the exteriors. Don't spawn seven farmhouse doors on top of them.
    [HarmonyPatch(typeof(BuildingController),"LoadSavedPlacedBuildings")]
    static class FarmBuildings
    {
        static void Prefix(PlacedBuildings ___placedBuildings,out List<PlacedBuilding> __state)
        {
            __state=null;
            if(Plugin.Current==null)return;
            var row=___placedBuildings.m;
            if(!row.buildings.Exists(b=>Homes.Slot(b)>0))return;
            __state=row.buildings;
            row.buildings=__state.FindAll(b=>Homes.Slot(b)==0);
        }
        static void Finalizer(PlacedBuildings ___placedBuildings,List<PlacedBuilding> __state)
        {
            if(__state!=null)___placedBuildings.m.buildings=__state;
        }
    }
}
