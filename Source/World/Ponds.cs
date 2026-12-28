using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LlamaCoop
{
    static class Ponds
    {
        static readonly AccessTools.FieldRef<PondPlacementController,GameObject> prefab=
            AccessTools.FieldRefAccess<PondPlacementController,GameObject>("pondPrefab");

        static readonly AccessTools.FieldRef<BuySellAnimal,VectorPointsList> natural=
            AccessTools.FieldRefAccess<BuySellAnimal,VectorPointsList>("pondList");

        internal static bool check; // a pond or a fish's home changed

        internal static void Apply(PlacedPonds state,string json)
        {
            check=true;
            var area=Plugin.Current?.area;
            var control=area==null || SceneTransition.transitionInProgress?null:Native.Find<PondPlacementController>();
            if(!control || control.placedPondObjects==null)
            {
                JsonUtility.FromJsonOverwrite(json,state);
                return;
            }
            var live=new Dictionary<(string,Vector2),GameObject>();
            var before=state.GetPlacedPonds(area);
            for(int i=0;i<before.Count && i<control.placedPondObjects.Count;i++)
                live[(before[i].name,before[i].position)]=control.placedPondObjects[i];
            JsonUtility.FromJsonOverwrite(json,state);

            // The game finds a pond's name by its place in this list.
            control.placedPondObjects.Clear();
            foreach(var pond in state.GetPlacedPonds(area))
            {
                var key=(pond.name,pond.position);
                if(live.TryGetValue(key,out var go) && go)live.Remove(key);
                else
                {
                    go=UnityEngine.Object.Instantiate(prefab(control),pond.position,Quaternion.identity);
                    PathGrid.Added(go);
                }
                control.placedPondObjects.Add(go);
            }
            foreach(var go in live.Values)if(go)PathGrid.Remove(go);
        }

        internal static bool Exists(string name) => !string.IsNullOrEmpty(name) &&
            (Native.Find<BuySellAnimal>()?.IsNaturalPond(name)==true || ((PlacedPonds)Plugin.Current.native.game.objects[Native.ponds]).Get(name)!=null);

        // Someone can fill in a pond just as someone else picks it. The game moves the fish of a removed pond to the farm's own.
        internal static void Rehome(Session s)
        {
            var shop=check?Native.Find<BuySellAnimal>():null;
            if(!shop)return;
            check=false;
            var pond=natural(shop).GetDefaultPond();
            foreach(var a in ((Animals)s.native.game.objects[Native.herd]).animalDict.Values)
            {
                if(a.type!=Type.Fish || a.wild || a.characterOwned || string.IsNullOrEmpty(a.home) || Exists(a.home))continue;
                a.home=pond.locationName;
                a.location=pond.value;
                if(s.local.Actor(a.id) is FishScript fish)Swim(fish);
                s.Touch(Native.herd);
            }
        }

        // Someone picked another pond for a fish that's here.
        internal static void Swim(FishScript fish)
        {
            var animal=fish.animalTrait;
            var menu=Native.Find<AnimalInformation>();
            if(!menu || !Exists(animal.home))return;
            animal.location=menu.FishHomePosition(animal.home);
            fish.transform.position=animal.location;
            fish.UpdateWater();
        }

        // The list stays open while someone else fills in a pond.
        [HarmonyPatch(typeof(AnimalInformation),"updateHome")]
        static class PickHome
        {
            static bool Prefix(AnimalInformation __instance,TMP_Dropdown target,global::Animal ___animalTraitInformation,List<string> ___dropdownHomeIds)
            {
                var s=Plugin.Current;
                if(s==null || !s.running || ___animalTraitInformation.type!=Type.Fish || ___animalTraitInformation.wild || Exists(___dropdownHomeIds[target.value]))return true;
                s.plugin.Note("That pond is gone.");
                __instance.SetupHomeDropdown(___animalTraitInformation);
                return false;
            }
        }

        [HarmonyPatch(typeof(PlacedPonds),"Add")]
        static class Dug
        {
            static void Postfix()=>Plugin.Current?.Touch(Native.ponds);
        }

        [HarmonyPatch(typeof(PondPlacementController),"RemovePlacedPond")]
        static class Filled
        {
            static void Postfix()
            {
                check=true;
                Plugin.Current?.Touch(Native.ponds);
            }
        }
    }
}
