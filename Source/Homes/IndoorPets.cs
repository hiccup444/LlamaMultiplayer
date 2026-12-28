using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(SpawnAnimal),"SpawnAll")]
    static class IndoorPets
    {
        static void Prefix(ref string ___sceneName)
        {
            int slot=Homes.Inside;
            if(slot>0)___sceneName=Homes.Room(slot);
        }
    }

    // Fetching a pet and saving a spot for it both use the Unity scene name.
    [HarmonyPatch]
    static class PetRoom
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AnimalInformation),"SetFollow");
            yield return AccessTools.Method(typeof(PlayerHouseAreas),"ReserveStandingPets");
        }

        static string Room(string scene)
        {
            if(scene!="PlayerHouse")return scene;
            int slot=Homes.Inside;
            return slot>0?Homes.Room(slot):scene;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var name=AccessTools.PropertyGetter(typeof(Scene),"name");
            foreach(var op in code)
            {
                yield return op;
                if(op.Calls(name))yield return CodeInstruction.Call(typeof(PetRoom),nameof(Room));
            }
        }
    }

    [HarmonyPatch(typeof(PlacementController),"ConvertToBlueprint")]
    static class PetBedPreview
    {
        // Someone else placing a bed would register our preview too.
        static void Prefix(GameObject go)
        {
            if(Plugin.Current?.running==true && go.CompareTag("animalBed"))go.tag="Untagged";
        }
    }

    [HarmonyPatch(typeof(AnimalList),"removeAnimal")]
    static class LeaveBed
    {
        // Send Home skips the usual wake-up.
        static void Postfix(AnimalList __instance,int id)=>Release(__instance,id);

        internal static void Release(AnimalList list,int id)
        {
            var room=list.animalBedController;
            if(Plugin.Current?.running==true && room && room.beds.Count>0)room.LeaveSleepSpot(id);
        }
    }

    [HarmonyPatch(typeof(global::Object),"OnDestroy")]
    static class PetBeds
    {
        // GetBeds adds new spots but never forgets the ones we pick up.
        static void Prefix(global::Object __instance)
        {
            if(!__instance.item || __instance.item.prefabType!=ItemPrefabType.AnimalBed || !__instance.PlacedByPlayer)return;
            var s=Plugin.Current;
            if(s?.running!=true || s.area==null || SceneTransition.transitionInProgress)return;
            var room=SceneLookup.One<AnimalBedController>();
            if(!room || room.gameObject.scene!=__instance.gameObject.scene)return;
            Vector2 spot=__instance.transform.position;
            // A replacement can arrive before Unity destroys the old one.
            foreach(var piece in __instance.placedItemsComplex.GetPlacedItems(s.area))
                if(piece.itemPosition==spot && s.native.Bag.itemDictionaryx.TryGet(piece.itemId)?.prefabType==ItemPrefabType.AnimalBed)return;
            room.beds.Remove(spot);
        }
    }

    [HarmonyPatch(typeof(TimeController),"PlaceNewborn")]
    static class CottageBirth
    {
        static bool Prefix(TimeController __instance,Animal baby,Animal mom)
        {
            if(Plugin.Current?.running!=true)return true;
            int slot=Homes.Parse(mom.scene);
            if(slot<=0)return true;
            var list=__instance.animalList;
            var mother=Homes.Inside==slot && list?list.GetComponent<AnimalList>().findAnimal(mom.id):null;
            baby.location=mother?(Vector2)mother.position:mom.location;
            baby.ChangeScene(mom.scene);
            return false;
        }
    }
}
