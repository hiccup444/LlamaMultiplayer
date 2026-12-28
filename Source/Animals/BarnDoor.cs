using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // The game copies the whole herd when a barn opens or the bell rings, then puts the copies back one at a time.
    // Someone may have sold or cared for an animal by then, so these only touch the live ones.
    static class BarnDoor
    {
        const int longestGap=5; // seconds between two animals, like the game
        static readonly HashSet<int> called=new HashSet<int>();
        static SpawnAnimal caller;

        internal static bool Waiting(SpawnAnimal spawn,int id) => caller==spawn && called.Contains(id);

        static readonly AccessTools.FieldRef<DinnerBell,Coroutine> ringing=AccessTools.FieldRefAccess<DinnerBell,Coroutine>("coroutine");

        // Someone else rang it first while our reply was on the way.
        internal static bool StandDown(DinnerBell bell)
        {
            if(!caller || caller.gameObject!=bell.spawnAnimal || called.Count==0)return false;
            called.Clear();
            caller=null;
            if(ringing(bell)!=null)bell.StopCoroutine(ringing(bell));
            ringing(bell)=null;
            return true;
        }

        static bool Free(Session s,Animal a) => a.age>=0 && !a.characterOwned && a.status==AnimalStatus.ONFARM && s.Leader(a.id)==null;

        static HashSet<int> Here(AnimalList actors)
        {
            actors.Prune();
            return new HashSet<int>(actors.list.Select(go=>go.GetComponent<GenericAnimal>()).Where(x=>x && x.animalTrait!=null).Select(x=>x.animalTrait.id));
        }

        [HarmonyPatch(typeof(BarnSwitch),"waitSpawn")]
        static class Open
        {
            static bool Prefix(BarnSwitch __instance,PlacedBuildings ___placedBuildings,int ___buildingId,ref IEnumerator __result)
            {
                var s=Plugin.Current;
                if(s==null || !s.started)return true;
                __result=ComeOut(s,__instance,___placedBuildings,___buildingId);
                return false;
            }
        }

        static IEnumerator ComeOut(Session s,BarnSwitch door,PlacedBuildings buildings,int id)
        {
            door.openBarn();
            yield return new WaitForSeconds(1);
            var herd=door.curAnimals.animalDict;
            var actors=door.animalList.GetComponent<AnimalList>();
            var spawner=door.spawnAnimal.GetComponent<SpawnAnimal>();
            var flags=(ObjectRetrievalStatuses)s.native.game.objects[Native.flags];
            string flag="barnOpen_"+id; // true means closed
            foreach(int next in herd.Keys.ToList())
            {
                if(s!=Plugin.Current || flags.GetStatus(flag))yield break;
                if(!herd.TryGetValue(next,out var animal) || animal.scene!=door.GetCurBarnSceneName() || !Free(s,animal))continue;
                var building=buildings.GetBuilding(id);
                if(building==null)yield break;
                if(actors.findAnimal(next))continue;
                animal.location=building.itemPosition+new Vector2(0,-3);
                animal.target=building.itemPosition-new Vector2(0,Random.Range(3,7));
                animal.ChangeScene(door.currentSceneInfo.sceneName);
                spawner.Spawn(animal,true);
                s.Touch(Native.herd);
                yield return new WaitForSeconds(Random.Range(0,longestGap));
            }
        }

        [HarmonyPatch(typeof(DinnerBell),"CallAnimalsHome")]
        static class Bell
        {
            static bool Prefix(DinnerBell __instance,PlacedBuildings ___placedBuildings,SceneController ___sceneController,SceneInfo ___sceneInfo,ref List<Animal> __result)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                var here=Here(__instance.animalList.GetComponent<AnimalList>());
                string scene=___sceneController.ActiveSceneVirtualName(),home=___placedBuildings.GetBuildingEntered().buildingName;
                __result=new List<Animal>();
                called.Clear();
                caller=__instance.spawnAnimal.GetComponent<SpawnAnimal>();
                foreach(var animal in __instance.curAnimals.animalDict.Values)
                {
                    if(animal.type==Type.Fish || animal.home!=home || here.Contains(animal.id) || !Free(s,animal))continue;
                    animal.location=___sceneInfo.entrance;
                    animal.ChangeScene(scene);
                    animal.target=___sceneInfo.entrance+new Vector2(0,Random.Range(2,6));
                    called.Add(animal.id);
                    __result.Add(animal);
                }
                s.Ring(scene,called.ToArray());
                s.Touch(Native.herd);
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnAnimal),"Spawn",typeof(Animal),typeof(bool))]
        static class Arrive
        {
            static bool Prefix(SpawnAnimal __instance,Animal a)
            {
                var s=Plugin.Current;
                if(s?.ComingHome(a)==true)return false;
                if(called.Count==0 || caller!=__instance || !called.Remove(a.id))return true;
                if(s?.running==true)s.AtDoor(a.id);
                return s==null || __instance.curAnimals.animalDict.TryGetValue(a.id,out var live) && live==a && Free(s,a) &&
                    a.scene==s.area && !__instance.animalGameObject.findAnimal(a.id);
            }
        }

        // Send Home expects to find the animal immediately after Spawn.
        [HarmonyPatch(typeof(DinnerBell),"SpawnSpecificAnimal")]
        static class OnTheWay
        {
            static bool Prefix(DinnerBell __instance,Animal animalTrait) =>
                Plugin.Current==null || !Plugin.Current.ComingHome(animalTrait) &&
                !Waiting(__instance.spawnAnimal.GetComponent<SpawnAnimal>(),animalTrait.id);
        }

        [HarmonyPatch(typeof(AnimalInformation),"SendHome")]
        static class SendHome
        {
            static bool Prefix(AnimalInformation __instance) => Plugin.Current?.CanWalk(__instance.animalTraitInformation)!=false;
        }

        // One of the parents may have been sold while the question was open.
        [HarmonyPatch(typeof(BreedScript),"confirm")]
        static class Breed
        {
            static bool Prefix(BreedScript __instance)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                bool Home(Animal a) => a!=null && __instance.curAnimals.animalDict.TryGetValue(a.id,out var live) &&
                    live.status==AnimalStatus.ONFARM && !live.characterOwned;
                if(Home(__instance.femaleAnimal) && Home(__instance.maleAnimal))return true;
                s.plugin.Note("One of those animals isn't on the farm anymore.");
                return false;
            }
        }
    }
}
