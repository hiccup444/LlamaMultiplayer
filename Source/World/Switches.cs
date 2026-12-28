using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Lamps and televisions. The game doesn't save these, so they're only shared until the farm closes.
    internal sealed class Switches
    {
        const int longestName=100, most=2000;
        const int lampsOn=17; // the hour lights in shops come on by themselves. They go off at midnight.
        readonly Session session;
        readonly Dictionary<string,(bool on,float when)> known=new Dictionary<string,(bool,float)>();
        readonly Dictionary<string,long> asked=new Dictionary<string,long>();
        long asks;
        bool applying;

        internal Switches(Session session){this.session=session;}

        // Hours since the first day.
        float Hour => session.native.Clock.days*24+session.native.Clock.time/3600;

        // Fixed ones go by where they are.
        string Name(Component thing)
        {
            string id=thing.TryGetComponent(out global::Object piece)?piece.itemInstanceId:null;
            if(!string.IsNullOrEmpty(id))return id;
            Vector2 at=thing.transform.position;
            return string.Format(CultureInfo.InvariantCulture,"{0} {1:0.0} {2:0.0}",session.area,at.x,at.y);
        }

        internal void Flipped(Component thing,bool on)
        {
            if(applying || !session.running || session.area==null)return;
            string name=Name(thing);
            asked[name]=++asks;
            session.AskHost(new Parcel{op="flip",key=name,pose=on?1:0,seq=asks});
        }

        [FromGuest("flip")]
        void Flip(string who,Parcel m)
        {
            if(m.key==null || m.key.Length>longestName || known.Count>=most && !known.ContainsKey(m.key))return;
            var news=new Parcel{op="switch",key=m.key,pose=m.pose,time=Hour,name=who,seq=m.seq};
            Hear(news);
            session.Broadcast(news);
        }

        [FromHost("switch")]
        void Hear(Parcel m)
        {
            // Ours is still on its way, so it comes after this one.
            if(asked.TryGetValue(m.key,out long mine))
            {
                if(m.name!=session.Me || m.seq!=mine)return;
                asked.Remove(m.key);
            }
            known[m.key]=(m.pose==1,m.time);
            if(session.running)ShowAll();
        }

        // Things in the scene load before we know which room this is.
        internal void ShowAll()
        {
            foreach(var lamp in Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None))Show(lamp);
            foreach(var tv in Object.FindObjectsByType<TV>(FindObjectsSortMode.None))Show(tv);
        }

        internal void CatchUp(string who)
        {
            foreach(var item in known)
                session.Send(who,new Parcel{op="switch",key=item.Key,pose=item.Value.on?1:0,time=item.Value.when});
        }

        internal void Show(Lamp lamp)
        {
            if(applying || session.area==null || !known.TryGetValue(Name(lamp),out var state) || lamp.isOpen==state.on)return;
            if(lamp.CompareTag("lamp") && session.area?.StartsWith("Building#")==true)
            {
                int day=session.native.Clock.days*24;
                if(state.when<(Hour>=day+lampsOn?day+lampsOn:day))return;
            }
            applying=true;
            try
            {
                lamp.ToggleLamp(state.on);
                if(lamp.interactableEntity)
                    lamp.interactableEntity.SetPromptTextType(state.on?InteractionUtil.PromptTextType.TurnOff:InteractionUtil.PromptTextType.TurnOn);
            }
            finally{applying=false;}
        }

        internal void Show(TV tv)
        {
            if(applying || session.area==null || !tv.interactableEntity || !known.TryGetValue(Name(tv),out var state) || tv.on==state.on)return;
            applying=true;
            try{tv.UpdateStatus();}
            finally{applying=false;}
        }
    }

    [HarmonyPatch]
    static class SwitchHooks
    {
        static Switches Now => Plugin.Current?.running==true?Plugin.Current.switches:null;

        [HarmonyPostfix,HarmonyPatch(typeof(Lamp),"ToggleLamp",new System.Type[0])]
        static void Lamp(Lamp __instance)=>Now?.Flipped(__instance,__instance.isOpen);

        [HarmonyPostfix,HarmonyPatch(typeof(TV),"UpdateStatus")]
        static void Tv(TV __instance)=>Now?.Flipped(__instance,__instance.on);

        // A shop turns its own lights on or off when it loads.
        [HarmonyPostfix,HarmonyPatch(typeof(Lamp),"ToggleLamp",typeof(bool))]
        static void Lit(Lamp __instance)=>Now?.Show(__instance);

        [HarmonyPostfix,HarmonyPatch(typeof(Lamp),"Start")]
        static void Placed(Lamp __instance)=>Now?.Show(__instance);

        [HarmonyPostfix,HarmonyPatch(typeof(TV),"Start")]
        static void Hung(TV __instance)=>Now?.Show(__instance);
    }
}
