using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        bool missedMorning;
        int weddingDay=-1;

        internal bool Available(int id,bool dating)
        {
            var me=native.Person;
            if(Promised(Me) && !(dating && me.datingCharId.Contains(id)))
            {
                plugin.Note("You're already engaged or married.");
                return false;
            }
            if(!taken.Contains(id) || dating && me.datingCharId.Contains(id) ||
                me.married==MarriedStatus.Engaged && me.engagedCharId==id ||
                me.married==MarriedStatus.Married && me.marriedCharId==id)return true;
            plugin.Note("They're already engaged or married.");
            return false;
        }

        internal bool CanGive(GenericCharacter actor,Item item)
        {
            if(!running || !item || !actor.info || actor.info is ChildrenInfo)return true;
            if(item.marriage && !actor.IsPartnerGift(item))
            {
                if(!Available(actor.info.id,false))return false;
                if(Homes.Settled)return true;
                plugin.Note(Homes.HasVacancy?"Visit a vacant cottage on The Green to move in.":
                    "You need a home to propose. All seven cottages are taken.");
                return false;
            }
            if(item.date && !actor.info.m.date)return Available(actor.info.id,true);
            return true;
        }

        // They left before the day report, which is where the game adds this up. Leaving during it counts too, since nothing is sent until morning.
        void PayMissedDay()
        {
            var me=native.Person;
            int earned=me.GetDailyTalked()+me.dailyGiftCharacter+me.dailyWalk+me.dailyGiftAnimal+2*(me.dailyAdoption+me.dailyQuest);
            if(earned==0)return;
            me.AddReputation(earned);
            plugin.Note($"You earned {earned} reputation on your last day here.");
        }

        void NewDay()
        {
            if(missedMorning)PayMissedDay();
            missedMorning=false;
            native.Person.clearDailies();
            Touch(Native.player);
            foreach(int i in native.npc)
            {
                ((CharacterInfo)native.game.objects[i]).ClearDailies();
                Touch(i);
            }
            foreach(int i in native.personal)
                if(native.game.objects[i] is ChildrenInfo child){child.ClearDailies();Touch(i);}
            FamilyMorning();
            if(Hosting)return;
            mailDue=morningNews=true;
            DailyStrays();
        }

        // Guests skip the farm's overnight simulation, including the wedding prompt, their birthday and the new year wish.
        void CheckMorningNews()
        {
            if(Hosting || PersonalScene || !clock || !clock.dateController || paused || ChangingDay ||
                SceneTransition.transitionInProgress)return;
            bool wedding=native.Person.married==MarriedStatus.Engaged &&
                native.Clock.days>=native.Person.playerMarriageDate && native.Clock.days!=weddingDay;
            if(!wedding && !morningNews ||
                !GameMenu || GameMenu.open || hero.blockAllActions ||
                !System.Enum.TryParse(area?.Split('#')[0],out Loader.Scene sceneId) || SceneController.IsMiniGameScene(sceneId))return;
            var date=clock.dateController.GetComponent<DateController>();
            if(!date || !date.specialEvents)return;
            morningNews=false;
            if(wedding)weddingDay=native.Clock.days;
            date.specialEvents.Check();
        }
    }

    [HarmonyPatch(typeof(Player),"breakUp")]
    static class LastDate
    {
        static void Postfix(Player __instance)
        {
            if(Plugin.Current!=null)Check(__instance);
        }

        internal static void Check(Player player)
        {
            if(player.married==MarriedStatus.Dating && player.datingCharId.Count==0)
                player.married=MarriedStatus.Single;
        }
    }

    // Keep the farm clock when the ceremony jumps to 10am.
    [HarmonyPatch(typeof(Wedding),"Start")]
    static class WeddingClock
    {
        static bool Prefix(Wedding __instance,out float? __state)
        {
            var s=Plugin.Current;
            __state=null;
            if(s==null)return true;
            s.venue=__instance;
            if(s.Attending)return false;
            __state=s.native.Clock.time;
            return true;
        }

        static void Postfix(float? __state)
        {
            if(!__state.HasValue)return;
            var clock=Object.FindFirstObjectByType<TimeController>();
            if(clock)clock.time=clock.currentTime.time=__state.Value;
        }
    }

    // Skipping Player.engage alone still spends the ring.
    [HarmonyPatch(typeof(GenericCharacter),"GiveItemGift")]
    static class GiftFromBag
    {
        static readonly System.Reflection.MethodInfo close=AccessTools.Method(typeof(GenericCharacter),"GeneralCloseSelection");

        static bool Prefix(GenericCharacter __instance,Item item) => Allowed(__instance,item);

        internal static bool Allowed(GenericCharacter actor,Item item)
        {
            if(Plugin.Current?.CanGive(actor,item)!=false)return true;
            close.Invoke(actor,null); // or they'd keep waiting for an answer
            return false;
        }
    }

    [HarmonyPatch(typeof(GenericCharacter),"GiveGift")]
    static class HeldGift
    {
        static bool Prefix(GenericCharacter __instance) =>
            GiftFromBag.Allowed(__instance,__instance.playerInventory.currentItem);
    }

    [HarmonyPatch(typeof(GenericCharacter),"UpdateCharacterStatus")]
    static class Romance
    {
        static bool Prefix(GenericCharacter __instance,Item curItem) => Plugin.Current?.CanGive(__instance,curItem)!=false;
    }
}
