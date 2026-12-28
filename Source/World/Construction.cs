using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // The farmer running the outdoor scene finishes construction, even if the host is inside.
    [HarmonyPatch(typeof(BuildingController),"OnTimeUpdate")]
    static class Construction
    {
        static bool Prefix(BuildingController __instance)
        {
            var s=Plugin.Current;
            return s==null || !s.running || s.area!="MainScene" ||
                __instance.buildingsUnderConstruction.Count==0 || s.simulation==s.Me;
        }

        static readonly AccessTools.FieldRef<BuildingPlacementController,PlacedBuilding> carried=
            AccessTools.FieldRefAccess<BuildingPlacementController,PlacedBuilding>("buildingBeingMoved");
        static readonly AccessTools.FieldRef<BuildingPlacementController,Confirmation> question=
            AccessTools.FieldRefAccess<BuildingPlacementController,Confirmation>("confirmation");

        // Confirming the old move would charge for a building that isn't there anymore.
        internal static void LetGo(PlacedBuilding building)
        {
            var place=Native.Find<BuildingPlacementController>();
            if(!place || !place.IsMoving || carried(place)!=building)return;
            if(question(place) && question(place).isActiveAndEnabled)question(place).cancel();
            place.GetComponent<PlacementManager>().EndPlacement();
            Plugin.Current?.plugin.Note("Someone else changed that building.");
        }

        static readonly AccessTools.FieldRef<BuildingPlacementController,GameObject> namePrompt=
            AccessTools.FieldRefAccess<BuildingPlacementController,GameObject>("birthAlert");

        // Putting the plans away doesn't close either question.
        internal static void CancelPlans()
        {
            var place=Native.Find<BuildingPlacementController>();
            if(!place || !place.InSession || place.IsMoving)return;
            var name=namePrompt(place);
            if(name && name.activeInHierarchy)name.GetComponent<Alert>().Close();
            else if(question(place) && question(place).isActiveAndEnabled)question(place).cancel();
        }

        // They still see where it was going, and can pick another spot.
        internal static void MakeRoom(Vector2 building)
        {
            var place=Native.Find<BuildingPlacementController>();
            var plan=place?blueprint(place):null;
            if(!plan || !question(place) || !question(place).isActiveAndEnabled || !Overlap(plan.transform.position,building))return;
            question(place).cancel();
            Plugin.Current?.plugin.Note(taken);
        }

        const string taken="Someone else is building there.";
        static bool Overlap(Vector2 plan,Vector2 built) => MapEdits.Overlap(plan.x-built.x,plan.y-built.y);
        static readonly AccessTools.FieldRef<PlacementController,GameObject> blueprint=
            AccessTools.FieldRefAccess<PlacementController,GameObject>("placeableObjectBlueprint");

        static PlacedBuilding offered;
        static readonly AccessTools.FieldRef<UpgradeBuildingsListCreator,Confirmation> offer=
            AccessTools.FieldRefAccess<UpgradeBuildingsListCreator,Confirmation>("confirmation");

        // The shop keeps the old price while it waits for an answer, then adds a level to whatever is there.
        internal static void Upgraded(PlacedBuilding building)
        {
            var shop=Object.FindFirstObjectByType<UpgradeBuildingsListCreator>();
            if(!shop)return;
            if(offered==building && offer(shop) && offer(shop).isActiveAndEnabled)
            {
                offer(shop).cancel();
                Plugin.Current?.plugin.Note("Someone else upgraded that building.");
            }
            shop.GetBuildingUpgrades();
        }

        [HarmonyPatch(typeof(UpgradeBuildingsListCreator),"OnUpgradeBuilding")]
        static class Offered
        {
            static void Prefix(Confirmation ___confirmation,out System.Action __state)=>__state=___confirmation.confirmFunction;

            static void Postfix(UpgradeBuildingsListCreator __instance,PlacedBuilding placedBuilding,
                Confirmation ___confirmation,System.Action __state)
            {
                var s=Plugin.Current;
                var buy=___confirmation.confirmFunction;
                if(s?.running!=true || buy==null || buy==__state)return;
                offered=placedBuilding;
                int level=placedBuilding.upgrade;
                ___confirmation.finallyFunction+=()=>offered=null;
                ___confirmation.confirmFunction=()=>{
                    if(!__instance || Plugin.Current!=s || !s.running)return;
                    var all=Homes.All;
                    if(placedBuilding.upgrade!=level || all.GetBuilding(placedBuilding.buildingId)!=placedBuilding)
                    {
                        s.plugin.Note("Someone else upgraded that building.");
                        return;
                    }
                    // Someone can spend the last of the money while this question is open.
                    var shop=__instance.shopInformation.GetComponent<ShopInformation>();
                    int need=all.GetWoodCostForNextUpgrade(placedBuilding);
                    int have=(int)__instance.inventory.GetItemCount("","Wood");
                    if(s.hero.playerMoney.initialValue<all.GetCostForNextUpgrade(placedBuilding))shop.noMoney();
                    else if(have<need)shop.noWood(need,have);
                    else buy();
                };
            }
        }

        [HarmonyPatch(typeof(BuildingPlacementController),"PlaceObject")]
        static class Placed
        {
            static void Postfix()=>Plugin.Current?.Touch(Native.buildings);
        }

        [HarmonyPatch(typeof(PlacedBuildings),"SetBuildingCompleted")]
        static class Completed
        {
            static void Postfix()=>Plugin.Current?.Touch(Native.buildings);
        }

        [HarmonyPatch(typeof(BuildingController),"RegisterBuildingCreation")]
        static class Started
        {
            // The spot can go while we're still thinking of a name.
            static bool Prefix(BuildingItem item,GameObject buildingBlueprintInstance,PlacedBuildings ___placedBuildings)
            {
                var s=Plugin.Current;
                if(s==null || !s.running ||
                    !___placedBuildings.GetBuildings().Exists(b=>Overlap(buildingBlueprintInstance.transform.position,b.itemPosition)))return true;
                Object.Destroy(buildingBlueprintInstance);
                s.native.Bag.AddItem(item,1); // the game takes one out next
                s.plugin.Note(taken);
                return false;
            }
            static void Postfix()=>Plugin.Current?.Touch(Native.buildings);
        }

        [HarmonyPatch(typeof(BuildingController),"RegisterBuildingUpgrade")]
        static class UpgradeStarted
        {
            static void Postfix()=>Plugin.Current?.Touch(Native.buildings);
        }
    }
}
