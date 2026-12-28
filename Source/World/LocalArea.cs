using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal class Spot
    {
        public int id;
        public float x,y;
        internal Spot(){}
        internal Spot(int id,Vector3 p)
        {
            this.id=id;
            x=Mathf.Round(p.x*50)/50;
            y=Mathf.Round(p.y*50)/50;
        }
    }

    internal sealed partial class LocalArea
    {
        internal readonly Dictionary<int,GenericCharacter> characters=new Dictionary<int,GenericCharacter>();
        internal readonly HashSet<GenericCharacter> hidden=new HashSet<GenericCharacter>();
        readonly Dictionary<int,GenericAnimal> animals=new Dictionary<int,GenericAnimal>();
        internal CharacterManager manager;
        internal readonly TownPace pace=new TownPace();

        float refreshAt;
        readonly List<TownPause> pauses=new List<TownPause>();

        internal void SetHold(GenericCharacter c,Delay hold)
        {
            for(int i=0;i<pauses.Count;i++)
            {
                var wait=pauses[i];
                if(wait.person!=c)continue;
                if(hold!=null)wait.At(hold);
                else
                {
                    wait.Resume();
                    pauses.RemoveAt(i);
                }
                return;
            }
            if(hold==null)return;
            pace.Forget(c);
            var pause=new TownPause(c);
            pause.At(hold);
            pauses.Add(pause);
        }

        internal void WalkTown(float now)
        {
            pace.Walk(now);
            for(int i=pauses.Count-1;i>=0;i--)
            {
                var wait=pauses[i];
                var c=wait.person;
                if(!c || !c.isActiveAndEnabled || !c.info ||
                    !characters.TryGetValue(c.info.id,out var current) || current!=c)
                {
                    wait.Resume();
                    pauses.RemoveAt(i);
                    continue;
                }
                wait.Step();
            }
        }

        internal void Clear()
        {
            foreach(var wait in pauses)wait.Resume();
            pauses.Clear();
            pace.Clear();
            ReleaseAnimals();
            foreach(var c in hidden) if(c)c.gameObject.SetActive(true);
            hidden.Clear();characters.Clear();animals.Clear();manager=null;
            refreshAt=0;
        }
        internal void Track(GenericAnimal a) => animals[a.animalTrait.id]=a;

        // Look these up while the screen is still dark.
        internal static void Prepare()
        {
            SceneLookup.One<AnimalList>();
            SceneLookup.One<SpawnAnimal>();
            SceneLookup.One<BuySellAnimal>();
        }

        static bool Known(GenericAnimal a)
        {
            var home=a.animalTrait.wild?SceneLookup.One<SpawnAnimal>()?.wildAnimals:a.curAnimals;
            return home && home.animalDict.TryGetValue(a.animalTrait.id,out var live) && live==a.animalTrait;
        }

        internal void Refresh()
        {
            bool refresh=Time.unscaledTime>=refreshAt;
            if(refresh || Townsfolk.arrived)
            {
                Townsfolk.arrived=false;
                Townsfolk.present.RemoveAll(c=>!c);
                foreach(var c in Townsfolk.present)
                    if(c.info && c.gameObject.activeInHierarchy)characters[c.info.id]=c;
            }

            if(!refresh)return;
            refreshAt=Time.unscaledTime+1;
            if(!manager)manager=UnityEngine.Object.FindFirstObjectByType<CharacterManager>();
            animals.Clear();
            var spawned=SceneLookup.One<AnimalList>()?.list;
            if(spawned==null)return;
            foreach(var go in spawned)
                if(go && go.TryGetComponent(out GenericAnimal a) && a.animalTrait!=null && !a.animalTrait.characterOwned && Known(a))Track(a);
        }
    }

    // Someone with several pets takes the same one along on every PC that day.
    [HarmonyPatch(typeof(GenericCharacter),"getRandomAnimal")]
    static class PetOfTheDay
    {
        static bool Prefix(GenericCharacter __instance,Animals ___curAnimals,GameObject ___spawnAnimal,ref GenericAnimal ___followingAnimal)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return true;
            var info=__instance.info;
            var pets=___curAnimals.animalDict.Values.Where(a=>a.characterOwned && a.charId==info.id && a.type!=Type.Fish);
            var pet=pets.OrderBy(a=>Seeds.For(s.worldSeed,"pet "+info.id+" "+a.id,s.Today)).ThenBy(a=>a.id).FirstOrDefault();
            if(pet==null)return false;
            ___followingAnimal=___spawnAnimal.GetComponent<SpawnAnimal>().SpawnCharAnimal(pet,__instance.transform);
            info.m.currentAnimalId=pet.id;
            return false;
        }
    }

    // Everyone who has appeared in the scene, so nothing has to search for them.
    [HarmonyPatch(typeof(GenericCharacter),"OnEnable")]
    static class Townsfolk
    {
        internal static bool arrived;
        internal static readonly List<GenericCharacter> present=new List<GenericCharacter>();
        static void Postfix(GenericCharacter __instance)
        {
            if(!present.Contains(__instance))present.Add(__instance);
            arrived=true;
        }
    }
}
