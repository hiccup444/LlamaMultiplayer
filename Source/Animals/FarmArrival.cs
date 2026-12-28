using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(SpawnAnimal),"SpawnAll")]
    static class FarmArrival
    {
        sealed class Batch
        {
            internal readonly List<Animal> animals=new List<Animal>();
            internal readonly HashSet<int> waiting=new HashSet<int>();
            internal SpawnAnimal spawner;
            internal Session session;
        }

        static Batch current;

        internal static bool Waiting(SpawnAnimal spawn,int id) =>
            current!=null && current.spawner==spawn && current.session==Plugin.Current && current.waiting.Contains(id);

        static bool Prefix(SpawnAnimal __instance,string ___sceneName)
        {
            var s=Plugin.Current;
            if(s==null || !s.started || ___sceneName!="MainScene")return true;
            current=null;
            var herd=__instance.curAnimals;
            if(!herd || herd!=s.native.game.objects[Native.herd] || herd.animalDict.Count<40)return true;

            var batch=new Batch{session=s,spawner=__instance};
            foreach(var animal in herd.animalDict.Values)
            {
                if(animal.age<0 || animal.characterOwned || animal.scene!=___sceneName && !animal.follow)continue;
                batch.animals.Add(animal);
                batch.waiting.Add(animal.id);
            }
            if(batch.animals.Count<40)return true;
            var colors=AccessTools.Field(typeof(CustomMonoBehaviour),"animalColors")?.GetValue(null) as AnimalColors;
            if(!colors)return true;
            foreach(var animal in herd.animalDict.Values)
            {
                if(animal.age<0 || animal.characterOwned)animal.SetAnimalColour(colors);
                else if(animal.follow)animal.ChangeScene(___sceneName);
            }
            var player=__instance.animalGameObject?.target;
            Vector2 center=player?(Vector2)player.position:Vector2.zero;
            float Distance(Animal a) => a.follow?-1:(a.location-center).sqrMagnitude;
            batch.animals.Sort((a,b)=>Distance(a).CompareTo(Distance(b)));
            current=batch;
            __instance.StartCoroutine(BringIn(batch));
            return false;
        }

        static IEnumerator BringIn(Batch batch)
        {
            var spawn=batch.spawner;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            int count=0;
            try
            {
                foreach(var animal in batch.animals)
                {
                    if(current!=batch || batch.session!=Plugin.Current || !spawn)yield break;
                    batch.waiting.Remove(animal.id);
                    if(animal.scene!="MainScene" || animal.age<0 || animal.characterOwned ||
                        !spawn.curAnimals.animalDict.TryGetValue(animal.id,out var live) || live!=animal)continue;
                    spawn.Spawn(animal);
                    // The animators and colliders also cost time after Spawn returns.
                    if(++count>=12 || timer.Elapsed.TotalMilliseconds>=5)
                    {
                        yield return null;
                        timer.Restart();
                        count=0;
                    }
                }
                if(current==batch && spawn && batch.session==Plugin.Current)spawn.FindAllParents();
            }
            finally
            {
                if(current==batch)current=null;
            }
        }
    }
}
