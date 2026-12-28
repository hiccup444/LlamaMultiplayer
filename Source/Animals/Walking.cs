using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        readonly Dictionary<int,string> leaders=new Dictionary<int,string>();
        readonly HashSet<int> walking=new HashSet<int>();
        readonly List<int> ended=new List<int>();
        readonly AnimalMotion leads=new AnimalMotion();
        readonly List<AnimalMotion.Sample> samples=new List<AnimalMotion.Sample>();
        float checkWalk;
        Animals Pets => (Animals)native.game.objects[Native.herd];

        internal string Leader(int id) => leaders.TryGetValue(id,out var who)?who:null;

        void UpdateLeaders()
        {
            var old=leaders.Keys.ToArray();
            leaders.Clear();
            foreach(var pair in people)
            {
                if(pair.Value.leading==null)continue;
                foreach(int id in pair.Value.leading)
                {
                    leaders[id]=pair.Key;
                    if(!old.Contains(id))local.ReleaseAnimal(id);
                }
            }
            foreach(int id in old)if(!leaders.ContainsKey(id))local.ReleaseAnimal(id);
            if(Hosting)farm.awayFromHome=leaders.Count==0?null:leaders.Keys.ToArray();
        }

        [FromGuest("lead")]
        void SetLead(string who,Parcel m)
        {
            int id=m.count;
            bool start=m.pose==1;
            var person=people[who];
            if(start)
            {
                var owner=Leader(id);
                if(owner!=null && owner!=who)
                {
                    Tell(who,new Parcel{op="leadDenied",count=id,name=people[owner].name+" is already walking this animal."});
                    return;
                }
                if(person.leading==null)person.leading=new HashSet<int>();
                if(!person.leading.Add(id))return;
            }
            else if(person.leading==null || !person.leading.Remove(id))return;
            UpdateLeaders();
            Roster();
        }

        internal bool CanWalk(Animal animal)
        {
            if(animal==null || animal.wild || animal.characterOwned)return true;
            var id=Leader(animal.id);
            if(id==null || id==Me)return true;
            plugin.Note(people[id].name+" is already walking this animal.");
            return false;
        }

        [FromHost("leadDenied")]
        void StopLeading(Parcel m)
        {
            int id=m.count;
            walking.Remove(id);
            if(hero && hero.riddenAnimal && hero.riddenAnimal.animalTrait.id==id)hero.UnsetRide();
            if(Pets.animalDict.TryGetValue(id,out var pet))
            {
                var actor=local.Actor(id);
                if(actor && pet.follow)actor.setAnimalUnfollow();
                pet.follow=false;
                var list=SceneLookup.One<AnimalList>();
                if(list)list.currentlyFollowingAnimals.Remove(pet);
            }
            plugin.Note(m.name);
        }

        void Lead(int id,bool start)
        {
            if(start ? !walking.Add(id) : !walking.Remove(id))return;
            if(start)local.ReleaseAnimal(id);
            AskHost(new Parcel{op="lead",count=id,pose=start?1:0});
        }

        internal void CheckLeads(bool force=false)
        {
            if(!running || !hero || !force && Now<checkWalk || SceneTransition.transitionInProgress)return;
            checkWalk=Now+.15f;
            var mount=hero.riddenAnimal?hero.riddenAnimal.animalTrait:null;
            ended.Clear();
            foreach(int id in walking)
                if(!Pets.animalDict.TryGetValue(id,out var pet) || pet.status!=AnimalStatus.ONFARM ||
                    !pet.follow && pet!=mount)ended.Add(id);
            foreach(int id in ended)Lead(id,false);
            foreach(var pet in Pets.animalDict.Values)
                if((pet.follow || pet==mount) && !pet.wild && !pet.characterOwned &&
                    pet.status==AnimalStatus.ONFARM && !walking.Contains(pet.id))Lead(pet.id,true);
        }

        internal void WriteLeads(Parcel msg)
        {
            if(walking.Count==0)return;
            samples.Clear();
            foreach(int id in walking)
            {
                var a=local.Actor(id);
                if(a && a.isActiveAndEnabled)samples.Add(new AnimalMotion.Sample(id,a.transform.position,AnimalPose.Read(a)));
            }
            msg.tracks=leads.Frame(samples,new View{x=msg.x,y=msg.y,w=30,h=30},Now);
            msg.time=Now;
        }

        internal void ReadLeads(Parcel msg)
        {
            if(msg.tracks!=null && msg.area==area && msg.tracks.Length%AnimalMotion.stride==0)
                local.Read(msg,Now,msg.key);
        }

        void SendAnimalsHome(string who)
        {
            var ids=people[who].leading;
            if(ids==null || ids.Count==0)return;
            ReturnPets(ids);
            ids.Clear();
            UpdateLeaders();
            if(!closed && running){Scan(true);Herd.Refresh(Pets,area);}
        }

        // The last autosave might be from the middle of a walk.
        void RecoverWalks()
        {
            if(farm.awayFromHome==null)return;
            ReturnPets(farm.awayFromHome);
            farm.awayFromHome=null;
            native.LocateAnimals();
            farm.Set(Native.herd,native.last[Native.herd]=native.Capture(Native.herd));
            if(scene)Herd.Refresh(Pets,scene.ActiveSceneVirtualName());
        }

        void ReturnPets(IEnumerable<int> ids)
        {
            var buildings=(PlacedBuildings)native.game.objects[Native.buildings];
            foreach(int id in ids)
            {
                if(!Pets.animalDict.TryGetValue(id,out var pet) || pet.status!=AnimalStatus.ONFARM)continue;
                var barn=buildings.GetBuildings().Find(b=>b.buildingName==pet.home);
                pet.follow=false;
                pet.location=pet.target=Vector2.zero;
                pet.ChangeScene(barn==null?"MainScene":Buildings.Room(barn,buildings.GetBuildingIdx(barn)));
            }
        }

        void ReturnAllAnimals()
        {
            foreach(var id in people.Keys)SendAnimalsHome(id);
        }
    }

    [HarmonyPatch(typeof(AnimalSelection),"SetFollow")]
    static class PickFollower
    {
        static bool Prefix(AnimalSelection __instance) => Plugin.Current?.CanWalk(__instance.animalTrait)!=false;
        static void Postfix() => Plugin.Current?.CheckLeads(true);
    }

    [HarmonyPatch(typeof(AnimalInformation),"SetFollow")]
    static class WalkFromCard
    {
        static bool Prefix(AnimalInformation __instance) => Plugin.Current?.CanWalk(__instance.animalTraitInformation)!=false;
        static void Postfix() => Plugin.Current?.CheckLeads(true);
    }

    [HarmonyPatch(typeof(BuySellAnimal),"sellAnimal")]
    static class SellFollower
    {
        static bool Prefix(Animal newAnimal) => Plugin.Current?.CanWalk(newAnimal)!=false;
    }

    [HarmonyPatch(typeof(BuySellAnimal),"adoptOutAnimal")]
    static class AdoptFollower
    {
        static bool Prefix(Animal newAnimal) => Plugin.Current?.CanWalk(newAnimal)!=false;
    }

    [HarmonyPatch(typeof(GenericAnimal),"CanRide")]
    static class RideCheck
    {
        static void Postfix(GenericAnimal __instance,ref bool __result)
        {
            var s=Plugin.Current;
            if(!__result || s==null)return;
            string who=s.Leader(__instance.animalTrait.id);
            if(who!=null && who!=s.Me)__result=false;
        }
    }
}
