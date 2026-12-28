using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // The game asks, then charges on yes without checking whether another player paid in the meantime.
    static class PaidOnce
    {
        static readonly FieldInfo shared=AccessTools.Field(typeof(CustomMonoBehaviour),"gameWideStatuses");

        static bool StillLocked(string id,string taken="Someone else already paid for that.")
        {
            var s=Plugin.Current;
            var statuses=(ObjectRetrievalStatuses)shared.GetValue(null);
            if(s==null || !s.running || !statuses.HasStatus(id) || statuses.GetStatus(id))return true;
            s.plugin.Note(taken);
            return false;
        }

        [HarmonyPatch]
        static class Fixtures
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Unlockables),"Pay");
                yield return AccessTools.Method(typeof(VendingMachine),"Pay");
            }

            static bool Prefix(string ___id)=>StillLocked(___id);
        }

        [HarmonyPatch(typeof(BuySellAnimal),"buyAnimal")]
        static class Animal
        {
            static bool Prefix(global::Animal newAnimal,Animals newShop,ref bool __result)
            {
                var s=Plugin.Current;
                if(s==null || !s.running || newShop.animalDict.ContainsKey(newAnimal.id))return true;
                s.plugin.Note("Someone else already bought that animal.");
                return __result=false;
            }
        }

        // The clinic and boarding charge for the animal you picked, wherever it is by then.
        static bool StillHome(ref global::Animal animal)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || animal==null)return true;
            if(!((Animals)s.native.game.objects[Native.herd]).animalDict.TryGetValue(animal.id,out var live))
            {
                s.plugin.Note("That animal isn't on the farm anymore.");
                return false;
            }
            animal=live;
            return true;
        }

        [HarmonyPatch(typeof(AnimalBoarding))]
        static class Boarding
        {
            [HarmonyPrefix,HarmonyPatch("ConfirmBoard")]
            static bool Board(AnimalBoarding __instance,ref global::Animal animal)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                if(StillHome(ref animal) && s.CanWalk(animal))
                {
                    if(!animal.pregnant)return true;
                    s.plugin.Note(animal.animalName+" is expecting now and has to stay home.");
                }
                __instance.ReloadLists();
                return false;
            }

            [HarmonyPrefix,HarmonyPatch("ConfirmPickUp")]
            static bool PickUp(AnimalBoarding __instance,ref global::Animal animal,BuySellAnimal ___buySellAnimal)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                if(!((Animals)s.native.game.objects[Native.boarded]).animalDict.TryGetValue(animal.id,out var live))
                    s.plugin.Note("Someone else already picked that animal up.");
                else if(live.type!=Type.Fish && !___buySellAnimal.CanBuyAnimal())
                    s.plugin.Note("Someone else filled the last space.");
                else
                {
                    animal=live;
                    // Its pond may be gone by now, and the game would stop halfway.
                    if(live.type==Type.Fish && !Ponds.Exists(live.home))live.home="";
                    return true;
                }
                __instance.ReloadLists();
                return false;
            }

            // Picking one up is free, so nothing else would send both lists together.
            [HarmonyPostfix,HarmonyPatch("ConfirmBoard")]
            static void Boarded()=>Send();

            [HarmonyPostfix,HarmonyPatch("ConfirmPickUp")]
            static void PickedUp()=>Send();

            static void Send()
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return;
                s.Touch(Native.herd);
                s.Touch(Native.boarded);
                s.Scan(true);
            }
        }

        [HarmonyPatch(typeof(VetInformation))]
        static class Clinic
        {
            static int quoted;

            [HarmonyPrefix,HarmonyPatch("HealAnimal")]
            static void Quote(global::Animal animal)=>quoted=100-animal.health;

            [HarmonyPrefix,HarmonyPatch("ConfirmHeal")]
            static bool Heal(ref global::Animal ___considerHealAnimal)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                if(!StillHome(ref ___considerHealAnimal))return false;
                if(100-___considerHealAnimal.health==quoted)return true;
                s.plugin.Note(___considerHealAnimal.animalName+"'s health changed. Check the price again.");
                return false;
            }

            [HarmonyPrefix,HarmonyPatch("ConfirmHealAll")]
            static bool HealAll(float curCost,Animals ___curAnimals)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                float cost=0;
                foreach(var animal in ___curAnimals.animalDict.Values)cost+=100-animal.health;
                if(cost==curCost)return true;
                s.plugin.Note("The herd changed. Check the price again.");
                return false;
            }
        }

        // Selling an animal that's expecting loses the litter, so the question has to say so. Someone can also heal it or make it younger.
        internal static bool StillAsked(global::Animal animal,bool expecting,int price)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || animal.pregnant==expecting && animal.GetSaleValue()==price)return true;
            s.plugin.Note(animal.pregnant==expecting?animal.animalName+"'s price changed. Check it again.":
                animal.animalName+(animal.pregnant?" is expecting now.":" isn't expecting anymore.")+" Check again before you decide.");
            return false;
        }

        [HarmonyPatch(typeof(AnimalInformation))]
        static class Sale
        {
            static bool expecting;
            static int price;

            [HarmonyPrefix,HarmonyPatch("sellAnimal")]
            static void Ask(global::Animal ___animalTraitInformation)
            {
                expecting=___animalTraitInformation.pregnant;
                price=___animalTraitInformation.GetSaleValue();
            }

            [HarmonyPrefix,HarmonyPatch("ConfirmAnimal")]
            static bool Sell(AnimalInformation __instance,global::Animal ___animalTraitInformation)
            {
                if(StillAsked(___animalTraitInformation,expecting,price))return true;
                __instance.update=true;
                return false;
            }
        }

        // Each animal gets one bath, dance and apple game a day. Someone else can finish theirs while we're still playing.
        [HarmonyPatch]
        static class AnimalGames
        {
            internal struct Before {internal global::Animal animal;internal bool done;internal float love,balance,earned,total;}
            static (object game,int animal,int day) mine;

            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(BathController),"TowelCoroutine"));
                yield return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(DanceController),"WinCo"));
                yield return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(CatchApplesController),"DropApple"));
                yield return AccessTools.Method(typeof(CatchApplesController),"CheckIfWon");
            }

            static object Game(object step)=>step is Component?step:AccessTools.Field(step.GetType(),"<>4__this").GetValue(step);

            static global::Animal Playing(object game)
            {
                if(game is DanceController dance)return dance.genericAnimal?dance.genericAnimal.animalTrait:null;
                return (global::Animal)AccessTools.Field(game.GetType(),"animal").GetValue(game);
            }

            static bool Done(object game,global::Animal animal)=>game is DanceController?animal.oceanCleaned:game is BathController?animal.bathed:animal.appleCaught;

            static void Prefix(object __instance,out Before __state)
            {
                __state=default;
                var s=Plugin.Current;
                if(s==null || !s.running || !s.hero)return;
                var game=Game(__instance);
                var animal=Playing(game);
                if(animal==null)return;
                __state=new Before{animal=animal,done=Done(game,animal),love=animal.love,balance=s.hero.playerMoney.initialValue,earned=s.native.Person.earnedMoney,total=s.native.Person.totalEarnedMoney};
            }

            static void Postfix(object __instance,Before __state)
            {
                var animal=__state.animal;
                var s=Plugin.Current;
                if(animal==null || s==null || animal.love==__state.love)return;
                var game=Game(__instance);
                var now=(game,animal.id,s.native.Clock.days);
                if(!__state.done || mine.Equals(now)){mine=now;return;}
                animal.love=__state.love;
                s.hero.playerMoney.initialValue=__state.balance;
                s.native.Person.earnedMoney=__state.earned;
                s.native.Person.totalEarnedMoney=__state.total;
                s.RefreshMoney();
                s.plugin.Note("Someone else already did that.");
            }
        }

        // A bigger chest costs more to upgrade again than the question said.
        [HarmonyPatch(typeof(StorageFurniture))]
        static class Chests
        {
            static int quoted;

            [HarmonyPrefix,HarmonyPatch("OfferUpgrade")]
            static void Quote(StorageFurniture __instance)
            {
                if(Plugin.Current?.hero?.canvasController.CheckIfCanvasOpened()==false)quoted=Cost(__instance);
            }

            [HarmonyPrefix,HarmonyPatch("PayForUpgrade")]
            static bool Pay(StorageFurniture __instance)
            {
                var s=Plugin.Current;
                if(s==null || !s.running || !__instance || quoted==Cost(__instance))return true;
                s.plugin.Note("Someone else already upgraded that chest.");
                return false;
            }

            static int Cost(StorageFurniture chest)=>StorageContents.NextUpgradeCost(chest.GetComponent<global::Object>().itemInstanceId);
        }

        [HarmonyPatch(typeof(WaterBin),"PayForUpgrade")]
        static class Bins
        {
            static bool Prefix(string ___upgradeId)=>StillLocked(___upgradeId);
        }

        // Hay that doesn't fit anymore stays in the bag.
        [HarmonyPatch(typeof(WaterBin),"PlaceHay")]
        static class Hay
        {
            static bool Prefix(WaterBin __instance,ref int quantity,string ___upgradeId)
            {
                var s=Plugin.Current;
                if(s==null || !s.running)return true;
                int room=WaterBin.CapacityFor((ObjectRetrievalStatuses)shared.GetValue(null),___upgradeId)-(int)__instance.binStatus.binStatusEnum;
                quantity=Mathf.Min(quantity,room);
                if(quantity>0)return true;
                s.plugin.Note("Someone else already filled that bin.");
                return false;
            }
        }

        [HarmonyPatch]
        static class Prompts
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PondPickup),"ConfirmPickUp");
                yield return AccessTools.Method(typeof(PickableGO),"ConfirmPickupBush");
            }

            static bool Prefix(MonoBehaviour __instance)
            {
                var s=Plugin.Current;
                if(s==null || !s.running || __instance && __instance.isActiveAndEnabled)return true;
                s.plugin.Note("Someone else already picked that up.");
                return false;
            }
        }

        // The password box doesn't look again before giving out the diamond.
        [HarmonyPatch(typeof(Treehouse),"CheckPassword")]
        static class Diamond
        {
            static bool Prefix(CanvasController ___canvasController)
            {
                if(StillLocked("TreehouseDiamond","Someone else already found that."))return true;
                ___canvasController.closeCanvas();
                return false;
            }
        }

        [HarmonyPatch(typeof(SeaweedGearUpgrade),"Buy")]
        static class SeaweedGear
        {
            static bool Prefix(int level)=>StillLocked("seaweedGear"+(level+1));
        }
    }
}
