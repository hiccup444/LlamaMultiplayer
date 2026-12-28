using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Strays are shared like the herd. Whoever runs the area adds new ones.
    // Every maze is called Forest in the game, so the saved record says whose maze it is.
    internal sealed class Strays
    {
        const string forest="Forest";
        const string maze="Maze#";
        const string group=maze+"group.";
        const int followers=5; // more half-tamed strays that come along, for each extra player

        readonly Animals wild;
        readonly string own;
        string run;
        internal bool filling;
        int players=1; // the most we've had this run, so losing someone's connection doesn't lose strays

        internal Strays(Animals wild,string who)
        {
            this.wild=wild;
            run=own=maze+who;
            foreach(var animal in wild.animalDict.Values)Localize(animal);
        }

        // When we last saw someone work on each one. The host's order counts, and goes to whoever could run the next floor.
        readonly Dictionary<int,(float love,int turn)> worked=new Dictionary<int,(float love,int turn)>();
        int turn;

        internal void Notice()
        {
            turn++;
            foreach(var animal in wild.animalDict.Values)
                if(!worked.TryGetValue(animal.id,out var last) || last.love!=animal.love)worked[animal.id]=(animal.love,turn);
            if(worked.Count<=wild.animalDict.Count)return;
            foreach(int id in worked.Keys.Where(id=>!wild.animalDict.ContainsKey(id)).ToArray())worked.Remove(id);
        }

        internal void Touched(Animal animal,float love) => worked[animal.id]=(love,++turn);

        internal Dictionary<int,int> Order => wild.animalDict.Values.Where(InMaze).Where(a=>worked.ContainsKey(a.id)).ToDictionary(a=>a.id,Worked);

        internal void Reorder(Dictionary<int,int> order)
        {
            if(order.Count==0)return;
            foreach(var pair in order)
                if(wild.animalDict.TryGetValue(pair.Key,out var animal))worked[pair.Key]=(animal.love,turn+pair.Value);
            turn+=order.Values.Max();
        }

        // The host might still be loading its way out.
        bool InMaze(Animal animal) => animal.scene.StartsWith(group) || InGroup && animal.scene==forest;

        int Worked(Animal animal) => worked.TryGetValue(animal.id,out var last)?last.turn:0;

        internal bool InGroup => run!=own;
        internal void Count(int here) => players=Math.Max(players,here);
        internal void NewRun() => players=1;
        internal string Run => run;

        internal string Shared(string record)
        {
            // Someone taming it still has a menu open. It isn't theirs until it joins the herd.
            return record.Replace("\"wild\":false","\"wild\":true").Replace("\"scene\":\""+forest+"\"","\"scene\":\""+run+"\"");
        }

        internal void Localize(Animal animal)
        {
            if(animal.scene==run)animal.scene=forest;
        }

        // floor is Forest#group.run.level, or null outside a group maze.
        internal void Enter(string floor)
        {
            string next=floor==null?own:maze+floor.Substring(forest.Length+1);
            if(next==run)return;
            foreach(var animal in wild.animalDict.Values)
            {
                if(animal.scene==forest)animal.scene=run;
                else if(animal.scene==next)animal.scene=forest;
            }
            run=next;
        }

        static float Progress(Animal animal) => animal.love+5+animal.cost/5;

        // The first one on a floor brings along the animals the group was already working on.
        internal void Fill(ForestGeneration generator,int seed)
        {
            if(InGroup)
            {
                if(wild.animalDict.Values.Any(a=>a.scene==forest))return;
                Follow();
            }
            var random=UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            filling=true;
            try {generator.GenerateAnimal();}
            finally
            {
                filling=false;
                UnityEngine.Random.state=random;
            }
        }

        // They come from the floor above, or from the group's last run.
        void Follow()
        {
            int level=Level(run);
            string floors=run.Substring(0,run.LastIndexOf('.')+1);
            var old=wild.animalDict.Values.Where(a=>a.scene.StartsWith(group) && (!a.scene.StartsWith(floors) || Level(a.scene)<level)).ToList();
            foreach(var animal in Best(old.Where(a=>!a.scene.StartsWith(floors) || Level(a.scene)==level-1)))animal.scene=forest;
            // Someone could still be on the floor above.
            foreach(var animal in old)
                if(animal.scene!=forest && animal.scene!=floors+(level-1))wild.animalDict.Remove(animal.id);
        }

        // The same ones ForestGeneration.KeepWorkedOnStrays would pick.
        List<Animal> Best(IEnumerable<Animal> animals)
        {
            Notice();
            return animals.Where(a=>a.wild && Progress(a)>.5f).OrderByDescending(Worked).ThenByDescending(a=>a.love>=0).ThenByDescending(Progress).ThenBy(a=>a.id)
                .Take(ForestGeneration.KeptStrayCap+followers*(players-1)).ToList();
        }

        static int Level(string scene) => int.TryParse(scene.Substring(scene.LastIndexOf('.')+1),out int level)?level:0;

        internal void EndGroup()
        {
            var all=wild.animalDict.Values.Where(InMaze).ToList();
            var kept=Best(all);
            foreach(var animal in all)
                if(!kept.Contains(animal))wild.animalDict.Remove(animal.id);
            NewRun();
        }
    }

    internal sealed partial class Session
    {
        const float busyTime=2; // seconds without a menu before giving up a stray
        internal Strays strays;
        readonly Dictionary<int,string> taming=new Dictionary<int,string>();
        bool fillArea,settleStrays;
        int asking;
        internal int befriending;
        float idleSince;
        Animals Wild => (Animals)native.game.objects[Native.wildAnimals];

        internal bool AddsStrays => simulation==Me && !settleStrays;
        internal void FillLater() => fillArea=true;

        // Runs once the area has loaded and the host has said who's in charge of it.
        void CheckStrays()
        {
            CheckTaming();
            strays.Count(people.Count);
            if(!settleStrays && !fillArea || simulation==null || SceneTransition.transitionInProgress)return;
            settleStrays=false;
            if(fillArea)
            {
                fillArea=false;
                var spawner=UnityEngine.Object.FindFirstObjectByType<SpawnWildAnimal>();
                if(simulation==Me && spawner)
                {
                    var generator=InMaze?UnityEngine.Object.FindFirstObjectByType<ForestGeneration>():null;
                    if(generator)strays.Fill(generator,Seeds.For(worldSeed,maze+" strays",native.Clock.days));
                    else if(!InMaze)Restock(spawner);
                    Touch(Native.wildAnimals);
                }
            }
            RefreshWorld(Native.wildAnimals);
        }

        bool InMaze => area!=null && area.StartsWith("Forest#");

        static readonly Func<SpawnWildAnimal,bool> belowCap=AccessTools.MethodDelegate<Func<SpawnWildAnimal,bool>>(AccessTools.Method(typeof(SpawnWildAnimal),"AnyBelowCap"));
        static readonly Func<SpawnWildAnimal,bool> belowMinimum=AccessTools.MethodDelegate<Func<SpawnWildAnimal,bool>>(AccessTools.Method(typeof(SpawnWildAnimal),"AnyBelowMinimum"));
        static readonly AccessTools.FieldRef<SpawnWildAnimal,int> strayCount=AccessTools.FieldRefAccess<SpawnWildAnimal,int>("animalCount");

        // The rest of SpawnWildAnimal.Start, which had to wait for the host.
        void Restock(SpawnWildAnimal spawner)
        {
            const int tries=30;
            if(!spawner.spawn)return;
            string here=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            int count=Wild.animalDict.Values.Count(a=>a.age>=0 && a.scene.Contains(here));
            strayCount(spawner)=count;
            if(count==0 && BreedScript.BeforeTownArrival && here=="MainScene")
                AccessTools.Method(typeof(SpawnWildAnimal),"SeedNewTown").Invoke(spawner,null);
            int most=spawner.sceneInfo.animalMaxSize;
            if(strayCount(spawner)>=most && !belowCap(spawner) && !belowMinimum(spawner))return;
            int attempt=0;
            do spawner.Spawn();
            while(attempt++<tries && (strayCount(spawner)<most/2 || belowCap(spawner)));
        }

        // The host only does this for the area it's running.
        void DailyStrays()
        {
            if(!AddsStrays)return;
            var spawner=UnityEngine.Object.FindFirstObjectByType<SpawnWildAnimal>();
            if(spawner)spawner.Spawn();
        }

        internal void Tend(Animal animal)
        {
            strays.Touched(animal,animal.love);
            if(!Hosting && strays.InGroup)AskHost(new Parcel{op="tended",count=animal.id,x=animal.love});
        }

        // Petting one doesn't always change how much it likes us, so its record can't tell the host.
        [FromGuest("tended")]
        void Tended(string who,Parcel m)
        {
            if(people[who].area?.StartsWith("Forest#group.")==true && Math.Abs(m.x)<50000 && Wild.animalDict.TryGetValue(m.count,out var stray))strays.Touched(stray,m.x);
        }

        [FromHost("tended",needsFarm:true)]
        void StrayOrder(Parcel m) => strays.Reorder(Wire.Read<Dictionary<int,int>>(m.data));

        internal void EndGroupStrays()
        {
            strays.EndGroup();
            Touch(Native.wildAnimals);
        }

        // Only one person at a time gets to finish taming an animal.
        internal bool CanTame(GenericAnimal actor)
        {
            int id=actor.animalTrait.id;
            if(!Wild.animalDict.ContainsKey(id))return true;
            if(befriending==id)return true;
            if(asking==0)
            {
                asking=id;
                AskHost(new Parcel{op="tame",count=id,pose=1});
            }
            return false;
        }

        [FromGuest("tame")]
        void Tame(string who,Parcel m)
        {
            taming.TryGetValue(m.count,out var other);
            if(m.pose==0)
            {
                if(other==who)taming.Remove(m.count);
                return;
            }
            bool here=Wild.animalDict.ContainsKey(m.count);
            string reason=!here?"That animal already has a home.":
                other!=null && other!=who && people.ContainsKey(other)?people[other].name+" is already befriending this animal.":null;
            string first=reason==null?FirstOfKind(m.count,who):null;
            if(first!=null)reason=people[first].name+" is befriending one of those too. Try again in a moment.";
            if(reason==null)
            {
                foreach(int id in taming.Where(t=>t.Value==who).Select(t=>t.Key).ToArray())taming.Remove(id);
                taming[m.count]=who;
            }
            Tell(who,new Parcel{op="tameAnswer",count=m.count,name=reason,pose=reason!=null && first==null?1:0});
        }

        // The first of a new kind pays a reward, so two people can't finish one at the same time.
        string FirstOfKind(int animal,string who)
        {
            var herd=(Animals)native.game.objects[Native.herd];
            var kind=Wild.animalDict[animal].type;
            if(herd.unlockedTypes.Contains(kind))return null;
            foreach(var other in taming)
                if(other.Value!=who && people.ContainsKey(other.Value) && Wild.animalDict.TryGetValue(other.Key,out var stray) && stray.type==kind)return other.Value;
            return null;
        }

        [FromHost("tameAnswer")]
        void TameAnswer(Parcel m)
        {
            if(asking!=m.count)return;
            asking=0;
            if(m.name!=null)
            {
                // If they only have to wait, the cake already did its part.
                if(m.pose==1)ReturnCake(m.count);
                plugin.Note(m.name);
                return;
            }
            befriending=m.count;
            cakeFor=0;
            idleSince=Now;
            var actor=local.Actor(m.count);
            if(actor && actor.isActiveAndEnabled && actor.animalTrait.wild)actor.trySetAnimalTamed();
        }

        int cakeFor;
        double cakes; // how many they had before offering one

        internal void OfferCake(int animal,Item cake)
        {
            cakeFor=animal;
            cakes=native.Bag.CountOf(cake);
        }

        // A wishing mooncake is used up before the animal is tamed, and someone else got there first.
        internal void ReturnCake(int animal)
        {
            if(cakeFor!=animal)return;
            cakeFor=0;
            var cake=native.Bag.itemDictionaryx.TryGet(ItemDictionary.WishingMooncake);
            if(cake && native.Bag.CountOf(cake)<cakes)native.Bag.AddItem(cake,1);
        }

        void CheckTaming()
        {
            if(befriending==0)return;
            if(!FreeToMove())idleSince=Now;
            if(Now-idleSince<busyTime)return;
            AskHost(new Parcel{op="tame",count=befriending});
            befriending=0;
        }

        internal void ForgetTaming(string who)
        {
            foreach(int id in taming.Where(t=>t.Value==who).Select(t=>t.Key).ToArray())taming.Remove(id);
        }
    }

    [HarmonyPatch(typeof(GenericAnimal),"trySetAnimalTamed")]
    static class TameOnce
    {
        static bool Prefix(GenericAnimal __instance)
        {
            var s=Plugin.Current;
            return s==null || !s.running || s.CanTame(__instance);
        }
    }

    // The game takes the fee first and moves the animal in once the message is closed. Someone could fill the barn in between,
    // so the fee waits and goes out together with the animal.
    [HarmonyPatch(typeof(GenericAnimal))]
    static class SkipFee
    {
        static readonly System.Reflection.MethodInfo price=AccessTools.PropertyGetter(typeof(GenericAnimal),"TameSkipPrice");
        static int promised,owed,owedFor;

        [HarmonyPrefix,HarmonyPatch("TrySkipGame")]
        static bool Skip(GenericAnimal __instance,CanvasController ___canvasController)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return true;
            int fee=(int)price.Invoke(null,null);
            if(s.hero.playerMoney.initialValue<fee)return true;
            promised=fee;
            __instance.setAnimalTamed();
            if(!__instance.animalTrait.wild)___canvasController.alert.StartAlert(WishUponALlama.Localization.Loc.Format("ui.money_spent_alert",fee));
            return false;
        }

        // Winning the game comes here too, and that's free.
        [HarmonyPrefix,HarmonyPatch("setAnimalTamed")]
        static void Tamed(GenericAnimal __instance,bool __runOriginal)
        {
            if(!__runOriginal){promised=0;return;}
            owed=promised;
            owedFor=__instance.animalTrait.id;
            promised=0;
        }

        internal static void Settle(Session s,Animals from,int animal)
        {
            if(owed==0 || animal!=owedFor || from!=s.native.game.objects[Native.wildAnimals])return;
            s.hero.playerMoney.initialValue-=owed;
            owed=0;
            s.RefreshMoney();
        }
    }

    [HarmonyPatch(typeof(GenericAnimal),"GiveItemGift")]
    static class MooncakeOffer
    {
        static void Prefix(GenericAnimal __instance,Item giftItem)
        {
            var animal=__instance.animalTrait;
            if(Plugin.Current?.running==true && giftItem && giftItem.Id==ItemDictionary.WishingMooncake && animal.wild && animal.love<0)
                Plugin.Current.OfferCake(animal.id,giftItem);
        }
    }

    [HarmonyPatch(typeof(SpawnWildAnimal),"Start")]
    static class ArrivingStrays
    {
        static void Postfix()
        {
            var s=Plugin.Current;
            if(s!=null && s.running)s.FillLater();
        }
    }

    [HarmonyPatch]
    static class NewStrays
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SpawnWildAnimal),"Spawn");
            yield return AccessTools.Method(typeof(SpawnWildAnimal),"SeedNewTown");
        }

        static bool Prefix()
        {
            var s=Plugin.Current;
            return s==null || !s.running || s.AddsStrays;
        }

        static void Postfix() => Plugin.Current?.Touch(Native.wildAnimals);
    }

    // Counts even when it didn't change how much they like us.
    [HarmonyPatch(typeof(ForestGeneration),"NoteStrayWorkedOn")]
    static class StrayWork
    {
        static void Postfix(Animal a)
        {
            var s=Plugin.Current;
            if(a!=null && a.wild && s?.strays!=null)s.Tend(a);
        }
    }

    [HarmonyPatch(typeof(ForestGeneration),"GenerateAnimal")]
    static class MazeStrays
    {
        static bool Prefix()
        {
            var s=Plugin.Current;
            if(s==null || !s.running || s.strays.filling)return true;
            s.FillLater();
            return false;
        }
    }

    // Someone else in the group may still be with them.
    [HarmonyPatch(typeof(ForestGeneration),"KeepWorkedOnStrays")]
    static class LeavingStrays
    {
        static bool Prefix()
        {
            var s=Plugin.Current;
            return s==null || !s.running || !s.strays.InGroup;
        }
    }

    [HarmonyPatch(typeof(Animals),"removeExistingAnimal")]
    static class AnimalGone
    {
        static void Postfix(Animals __instance,int __0)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return;
            SkipFee.Settle(s,__instance,__0);
            s.Touch(Native.wildAnimals);
            s.Touch(Native.herd);
        }
    }
}
