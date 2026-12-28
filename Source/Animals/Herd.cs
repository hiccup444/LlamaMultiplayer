using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    internal static class Herd
    {
        internal static bool Tracks(int row) => row==Native.herd || row==Native.wildAnimals;

        static readonly HashSet<int> changed=new HashSet<int>();
        static readonly HashSet<int> moved=new HashSet<int>(); // fish that got another pond

        internal static void Apply(Animals herd,HerdRecords now,HerdRecords next)
        {
            string area=Plugin.Current?.area;
            var strays=Plugin.Current?.strays;
            foreach(int id in next.Ids)
            {
                string record=next[id];
                if(now[id]==record && herd.animalDict.ContainsKey(id))continue;
                changed.Add(id);
                // The animal in the world, its menu and the barn all keep this reference.
                if(!herd.animalDict.TryGetValue(id,out var animal))
                {
                    herd.animalDict[id]=animal=new Animal();
                    Coats.Read(record,animal);
                    if(animal.wild)strays?.Localize(animal);
                    else if(animal.type==Type.Fish)Ponds.check=true; // back from boarding
                    continue;
                }
                bool here=Here(animal,area);
                Vector2 location=animal.location,target=animal.target;
                string home=animal.home;
                bool joining=!animal.wild; // tamed, with its messages still open
                string before=Coats.Keys(animal.coloring);
                Coats.Read(record,animal);
                if(before!=Coats.Keys(animal.coloring))Coats.Redraw(animal);
                if(animal.wild)strays?.Localize(animal);
                if(joining)animal.wild=false;
                if(animal.type==Type.Fish && animal.home!=home)Ponds.check=true;
                if(!here || !Here(animal,area))continue;
                if(animal.type==Type.Fish && animal.home!=home)
                {
                    moved.Add(id);
                    continue;
                }
                // It's already walking around in front of us.
                animal.location=location;
                animal.target=target;
            }
            foreach(int id in now.Ids)
                if(next[id]==null)herd.animalDict.Remove(id);
            if(now.Types!=next.Types)herd.unlockedTypes=JArray.Parse(next.Types).Select(i=>(Type)(int)i).ToList();
            herd.maxFollowingAnimals=next.MaxFollowing;
        }

        static bool Here(Animal a,string area) => area!=null && a.age>=0 && !a.characterOwned &&
            a.status==AnimalStatus.ONFARM && (a.scene==area || a.scene=="Barn" && area=="Barn#1" ||
            a.wild && a.scene=="Forest" && area.StartsWith("Forest#"));

        internal static void Refresh(Animals herd,string area)
        {
            if(area==null || SceneTransition.transitionInProgress)return;
            var spawn=SceneLookup.One<SpawnAnimal>();
            if(!spawn || !spawn.animalGameObject)return;
            bool wild=herd==spawn.wildAnimals;
            if(!wild && spawn.curAnimals!=herd)return;
            var actors=spawn.animalGameObject;
            var present=new HashSet<int>();
            var moves=new HashSet<int>(); // came or went just now
            var s=Plugin.Current;
            var adoption=s?.adoption;
            actors.Prune();
            for(int i=actors.list.Count-1;i>=0;i--)
            {
                var go=actors.list[i];
                var actor=go.GetComponent<GenericAnimal>();
                if(!actor || actor.curAnimals!=spawn.curAnimals)continue;
                // The adoption scene still needs the animal for its goodbye.
                if(adoption && adoption.animalGO==go.transform)continue;
                var a=actor.animalTrait;
                if(a==null || a.characterOwned || (a.wild || spawn.wildAnimals.animalDict.ContainsKey(a.id))!=wild)continue;
                if(!herd.animalDict.TryGetValue(a.id,out var live) || !Here(live,area))
                {
                    actors.list.RemoveAt(i);
                    LeaveBed.Release(actors,a.id);
                    actors.currentlyFollowingAnimals.Remove(a);
                    moves.Add(a.id);
                    go.SetActive(false);
                    Object.Destroy(go);
                    continue;
                }
                present.Add(a.id);
                if(a!=live)actor.createAnimal(live);
                if(changed.Remove(a.id))actor.RefreshDoneIcons();
                if(moved.Remove(a.id) && actor is FishScript fish)Ponds.Swim(fish);
            }
            foreach(var a in herd.animalDict.Values)
            {
                if(!Here(a,area) || present.Contains(a.id) || FarmArrival.Waiting(spawn,a.id) ||
                    BarnDoor.Waiting(spawn,a.id) || s?.ComingHome(a)==true)continue;
                spawn.Spawn(a);
                moves.Add(a.id);
            }
            if(wild)return;
            if(moves.Count>0)MatchParents(spawn,moves);
            Favorites.Check(herd);
        }

        // The game only does this while an area loads. Without it, a baby waits forever for a parent someone led away.
        static void MatchParents(SpawnAnimal spawn,HashSet<int> moves)
        {
            foreach(var go in spawn.animalGameObject.list)
            {
                if(!go || !go.TryGetComponent(out GenericAnimal baby))continue;
                var a=baby.animalTrait;
                if(a==null || a.age>4 || a.characterOwned || a.follow || a.type==Type.Fish || !moves.Contains(a.momId) && !moves.Contains(a.dadId))continue;
                baby.parent=spawn.findParent(a.momId);
                if(!baby.parent)baby.parent=spawn.findParent(a.dadId);
                if(baby.parent)
                {
                    baby.FollowParent();
                    continue;
                }
                baby.followParent=false;
                baby.disableAStar();
                baby.setRandomPosition();
            }
        }
    }

    [HarmonyPatch]
    static class AnimalCare
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(GenericAnimal),"givePet");
            yield return AccessTools.Method(typeof(GenericAnimal),"PetRecord");
            yield return AccessTools.Method(typeof(GenericAnimal),"GiveItemGift");
        }

        static void Postfix()
        {
            Plugin.Current?.Touch(Native.herd);
            Plugin.Current?.Touch(Native.wildAnimals);
        }
    }
}
