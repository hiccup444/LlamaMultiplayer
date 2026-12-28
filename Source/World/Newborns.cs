using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // The host's morning waits for a name. Guests get the same prompt and the first answer counts.
    internal sealed class Newborns
    {
        readonly Session session;
        internal Newborns(Session session) {this.session=session;}

        const int maxPetName=13; // Alert.AnimalNameCharacterLimit
        int naming=-1;
        Alert nursery;
        Parcel newborn;
        string birthNews,namedBy;
        internal bool Naming => naming>=0;

        internal Action<string,int> OfferName(Alert prompt,Animal baby,Action<string,int> confirm)
        {
            nursery=prompt;
            naming=baby.id;
            namedBy=null;
            session.Broadcast(new Parcel{op="birth",seq=session.round,count=baby.id,name=baby.animalName});
            return (name,id)=>{
                string home=prompt.PickedHome;
                confirm(name,id);
                naming=-1;
                if(namedBy!=null)Announce(session.people[namedBy].name,name);
                session.Broadcast(new Parcel{op="named",seq=session.round,count=id,name=name,key=namedBy??session.Me,data=home});
            };
        }

        [FromGuest("nameBaby")]
        void NameBaby(string who,Parcel m)
        {
            string name=Alert.StripTagOpen(m.name)?.Trim();
            if(m.seq!=session.round || m.count!=naming || !nursery || string.IsNullOrEmpty(name) || name.Length>maxPetName)return;
            namedBy=who;
            nursery.input.GetComponent<TMPro.TMP_InputField>().text=name;
            if(nursery.PickedHome!=null)
            {
                nursery.homeDropdown.Hide();
                int pick=Homes(nursery).IndexOf(m.key);
                if(pick>=0)nursery.homeDropdown.SetValueWithoutNotify(pick);
            }
            nursery.submit();
        }

        static readonly AccessTools.FieldRef<Alert,List<string>> homes=AccessTools.FieldRefAccess<Alert,List<string>>("homeIds");
        static List<string> Homes(Alert prompt) => homes(prompt);

        [FromHost("birth")]
        void BabyArrived(Parcel m)
        {
            if(m.seq!=session.round || !session.startingDay)return;
            Close();
            newborn=m;
        }

        // Finish reading the summary before the next prompt opens over it.
        internal void Check()
        {
            if(newborn==null || !session.WaitingForMorning || !session.confirmed || session.ReadingSummary || Naming)return;
            var m=newborn;
            newborn=null;
            var herd=((Animals)session.native.game.objects[Native.herd]).animalDict;
            if(!session.clock || !session.clock.birthModal || !session.GameMenu || !herd.TryGetValue(m.count,out var baby))return;
            var mom=herd.Values.FirstOrDefault(a=>a.pregnant && a.babyId!=null && a.babyId.Contains(baby.id));
            string sex=Loc.Get(baby.gender=="Female"?"animal.sex.female":"animal.sex.male");
            string question=mom!=null?Loc.Format("ui.birth_prompt",mom.animalName,sex):
                Loc.SubstituteNames(Loc.Format("ui.lorrie_baby_prompt",sex));
            var choices=new object[]{baby,null,null};
            AccessTools.Method(typeof(TimeController),"BarnChoices").Invoke(session.clock,choices);
            naming=baby.id;
            nursery=session.clock.birthModal.GetComponent<Alert>();
            session.heldControls?.EnablePlayer();
            nursery.initiateBirthAlert(question,(name,id)=>{
                session.AskHost(new Parcel{op="nameBaby",seq=session.round,count=id,name=name,key=nursery.PickedHome});
                LeaveNursery();
            },baby,baby.id,(List<string>)choices[1],(List<string>)choices[2],LeaveNursery);
            nursery.input.GetComponent<TMPro.TMP_InputField>().text=m.name;
        }

        // Closing the prompt leaves the choice to someone else.
        void LeaveNursery()
        {
            if(!Naming)return;
            naming=-1;
            session.GameMenu?.closeCanvas();
            session.KeepControlsOff();
        }

        [FromHost("named")]
        void BabyNamed(Parcel m)
        {
            if(m.seq!=session.round)return;
            if(newborn?.count==m.count)newborn=null;
            if(m.key!=session.Me && session.people.TryGetValue(m.key,out var farmer))
                Announce(farmer.name,m.name);
            if(naming==m.count)Close();
        }

        internal void Close()
        {
            newborn=null;
            if(session.Hosting || !Naming || !nursery)return;
            nursery.Close();
            LeaveNursery();
        }

        void Announce(string farmer,string baby)
        {
            string news=farmer+" named the newborn "+baby+".";
            birthNews=birthNews==null?news:birthNews+"\n"+news;
        }

        // Notices stay hidden until the day starts.
        internal void ShareNews()
        {
            if(birthNews!=null)session.plugin.Note(birthNews);
            birthNews=null;
        }
    }

    [HarmonyPatch(typeof(Alert),"initiateBirthAlert")]
    static class BirthPrompt
    {
        static void Prefix(Alert __instance,ref Action<string,int> newConfirmFunction,Animal instance)
        {
            var s=Plugin.Current;
            if(s!=null && s.Hosting && s.ChangingDay)newConfirmFunction=s.newborns.OfferName(__instance,instance,newConfirmFunction);
        }
    }
}
