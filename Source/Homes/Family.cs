using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Save the date with the kids. lastVisit can change before the nursery catches up.
    internal struct FamilyDays
    {
        public int day,partner,marriedOn;

        internal FamilyDays(int day,int partner=-1,int marriedOn=-1)
        {
            this.day=day;
            this.partner=partner;
            this.marriedOn=marriedOn;
        }

        internal bool Waiting(Player me) => partner>=0 && me.married==MarriedStatus.Married &&
            me.marriedCharId==partner && me.playerMarriageDate==marriedOn;

        internal static bool Offer(int seed,string farmer,int day) =>
            day>0 && day%7==0 && (Seeds.For(seed,"kids "+farmer,day)&1)==0;
    }

    internal sealed partial class Farmer
    {
        public FamilyDays? family;
    }

    internal sealed partial class Session
    {
        FamilyDays? family;
        bool familyChanged,refreshKids,nameLater;
        ChildrenInfo due;
        Alert namePrompt;
        float nextFamilyCheck;
        int birthReminder=-1;
        static readonly MethodInfo ask=AccessTools.Method(typeof(EventController),"KidRequest");
        static readonly MethodInfo nameChild=AccessTools.Method(typeof(EventController),"ChildBorn");
        static readonly MethodInfo growUp=AccessTools.Method(typeof(EventController),"ChildHasSwitchedAgeGroups");

        void InitFamily()
        {
            if(Hosting)
            {
                var owner=farm.players[Me];
                namingParent=owner.namingParent;
                parents=owner.sharedKids;
                family=owner.family??=new FamilyDays(Today);
            }
            if(!family.HasValue)
            {
                family=new FamilyDays(Today);
                familyChanged=true;
            }
            FamilyMorning();
        }

        // A child can have the same slot as the firstborn on another PC.
        // Only ever age the four rows that came with our own farmer.
        internal void FamilyMorning()
        {
            if(!family.HasValue)return;
            var before=family.Value;
            int days=Math.Max(0,Today-before.day);
            if(days>0)nameLater=false;
            due=null;
            bool expecting=false;
            foreach(int i in native.personal)
            {
                if(!(native.game.objects[i] is ChildrenInfo kid))continue;
                if(kid.m.status==CharacterInfo.LifeStatus.Unborn)
                {
                    expecting=true;
                    if(kid.m.birthday<=Today && (namingParent==null || namingParent==Me))due=kid;
                }
                if(days==0 || kid.m.status!=CharacterInfo.LifeStatus.Born || kid.m.age>=180)continue;
                var stage=kid.GetAgeGroup();
                kid.m.age=Math.Min(180,kid.m.age+Math.Min(days,Math.Max(0,Today-kid.m.birthday)));
                refreshKids|=kid.GetAgeGroup()!=stage;
                Touch(i);
            }

            var me=native.Person;
            bool eligible=!expecting && me.married==MarriedStatus.Married && me.childrenCharId.Count<ChildrenManager.MaxNumChildren;
            bool waiting=eligible && before.Waiting(me);
            if(days==0 && (waiting || before.partner<0))return;
            if(!waiting && eligible && days==1 && !missedMorning && AtMyHouse() &&
                Homes.Level(Homes.Mine)>=2 && FamilyDays.Offer(worldSeed,Me,Today))waiting=true;
            family=waiting?new FamilyDays(Today,me.marriedCharId,me.playerMarriageDate):new FamilyDays(Today);
            familyChanged=true;
        }

        void RestoreFamily(FamilyDays saved)
        {
            family=saved;
            familyChanged=false;
            refreshKids=true;
            FamilyMorning();
        }

        bool AtMyHouse() => Homes.Settled && Homes.Inside==Homes.Mine;

        bool AtNursery()
        {
            if(AtMyHouse())return true;
            // A guest can move in before claiming a cottage and split up before the birth.
            if(!due || Homes.Settled || parents==null || !parents.TryGetValue(native.game.objects.IndexOf(due),out var parent))return false;
            int door=Homes.Inside;
            return door>=0 && (homes[door]?.owner==parent.id || homes[door]?.partner==parent.id);
        }

        void CloseFamily()
        {
            visitingKids.Clear();
            // Alert.OnDisable needs the input provider, which goes away first on unload.
            if(namePrompt && namePrompt.isActiveAndEnabled && Controls()!=null)
                namePrompt.gameObject.SetActive(false);
        }

        void CheckFamily()
        {
            if(!family.HasValue || ChangingDay || reportOwed || leavingFarm || paused || pending ||
                PersonalScene || SceneTransition.transitionInProgress || !clock || !hero)return;
            if(Hosting && nurseryDay!=Today)CheckNurseries();
            if(Today>family.Value.day)FamilyMorning();
            visitingKids.Visit(this);
            if(nameLater && !AtNursery())nameLater=false;
            if(!refreshKids && !due && family.Value.partner<0)return;
            if(Now<nextFamilyCheck || !GameMenu || GameMenu.open || hero.blockAllActions || InBed)return;
            nextFamilyCheck=Now+.5f;
            var events=clock.EventController?clock.EventController.GetComponent<EventController>():null;
            if(!events)return;
            if(refreshKids && Townsfolk)
            {
                refreshKids=false;
                growUp.Invoke(events,null);
            }
            if(!AtNursery())
            {
                if(due && due.m.status==CharacterInfo.LifeStatus.Unborn && birthReminder!=Today && !nameLater)
                {
                    if(Homes.Settled)plugin.Note("Your baby is due. Go home to choose a name.");
                    else if(parents!=null && parents.TryGetValue(native.game.objects.IndexOf(due),out var other))
                        plugin.Note("Your baby is due. Visit "+other.name+"'s house to choose a name.");
                    birthReminder=Today;
                }
                return;
            }
            if(due)
            {
                if(due.m.status==CharacterInfo.LifeStatus.Unborn)
                {
                    if(nameLater)return;
                    events.StartCoroutine((IEnumerator)nameChild.Invoke(events,new object[]{due}));
                    namePrompt=events.birthModal.GetComponent<Alert>();
                    namePrompt.onClosed+=()=>{
                        namePrompt=null;
                        if(!due || closed)return;
                        // Escape with an empty name shouldn't leave the canvas open.
                        nameLater=true;
                        if(GameMenu && GameMenu.open)GameMenu.closeCanvas();
                    };
                }
                else due=null;
                return;
            }
            if(family.Value.partner<0)return;
            FamilyMorning();
            if(!family.Value.Waiting(native.Person) || Homes.Level(Homes.Mine)<2)return;
            ask.Invoke(events,new object[]{Today});
            var prompt=events.confirmation.GetComponent<Confirmation>();
            var yes=prompt.confirmFunction;
            var no=prompt.cancelFunction;
            prompt.confirmFunction=()=>{
                if(!AtMyHouse() || !family.Value.Waiting(native.Person) || Homes.Level(Homes.Mine)<2 ||
                    native.Person.ReachedMaxNumChildren() || events.characterGroup.ContainsUnbornChild())
                {
                    no();
                    return;
                }
                yes();
                AnswerFamily();
            };
            prompt.cancelFunction=()=>{no();AnswerFamily();};
        }

        internal void AnswerFamily()
        {
            family=new FamilyDays(Today);
            due=null;
            Touch(Native.player);
            Touch(Native.mailbox);
            ChildrenChanged();
            Scan(true);
        }

        internal void ChildrenChanged()
        {
            familyChanged=true;
            foreach(int i in native.personal)
                if(native.game.objects[i] is ChildrenInfo)Touch(i);
        }
    }

    [HarmonyPatch(typeof(Children),"SetFollow")]
    static class FamilyWalk
    {
        static bool Prefix(Children __instance)=>!Classmate.Visiting(__instance);
        static void Postfix(bool __runOriginal)
        {
            if(__runOriginal)Plugin.Current?.ChildrenChanged();
        }
    }

    // The host gets the vanilla overnight event. Everyone else gets a clock update.
    [HarmonyPatch(typeof(EventController),"MarriageEvents")]
    static class FamilyDay
    {
        static bool Prefix()
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return true;
            s.FamilyMorning();
            return false;
        }
    }

    [HarmonyPatch]
    static class FamilyPrompts
    {
        static System.Collections.Generic.IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CharacterGroup),"AgeChildren");
            yield return AccessTools.Method(typeof(CharacterGroup),"childBirthEvent");
        }
        static bool Prefix() => Plugin.Current?.running!=true;
    }

    [HarmonyPatch(typeof(EventController),"saveChildNameFunction")]
    static class FamilyName
    {
        static void Postfix(ChildrenInfo childrenInfo)
        {
            if(Plugin.Current?.running==true && childrenInfo.m.status==CharacterInfo.LifeStatus.Born)
            {
                // If nobody was home on the due date, the baby arrived today.
                childrenInfo.m.birthday=Plugin.Current.Today;
                childrenInfo.TopsColorId(Plugin.Current.hero.colors);
                Plugin.Current.AnswerFamily();
            }
        }
    }
}
