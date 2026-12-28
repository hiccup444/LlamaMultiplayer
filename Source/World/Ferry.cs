using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(IslandTicket),"confirmTravel")]
    static class Ferry
    {
        const int fare=200;

        internal static bool GoesTo(string area) => area=="Island" || area=="WaterfallCove";

        static bool Prefix(IslandTicket __instance)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || s.Hosting || !GoesTo(__instance.sceneinfo.sceneName))return true;
            if(s.boarding)return false;
            if(s.hero.playerMoney.initialValue<fare)return true; // show the game's usual message
            s.plugin.StartCoroutine(s.Board(__instance,fare));
            return false;
        }

        // If the reply never reaches them, they still paid. Start them at the dock when they rejoin.
        internal static void Arrive(Farmer farmer,Parcel ticket)
        {
            var player=JObject.Parse(farmer.personal[Native.player]);
            var at=JObject.Parse(farmer.personal[Native.position]);
            player["lastScene"]="MainScene";
            player["saveScene"]=ticket.area;
            at["initialValue"]=new JObject{["x"]=ticket.x,["y"]=ticket.y};
            farmer.personal[Native.player]=Native.Compact(player);
            farmer.personal[Native.position]=Native.Compact(at);
        }
    }

    // Loading by scene name uses the cabin entrance, even if we were down at the boat.
    [HarmonyPatch(typeof(SceneTransition),"PlayerTransitionSavedScene")]
    static class ReturnToDock
    {
        static void Prefix(SceneTransition __instance,out Vector2? __state)
        {
            __state=Plugin.Current!=null && Ferry.GoesTo(__instance.player.saveScene)
                ? __instance.playerStorage.initialValue : (Vector2?)null;
        }

        static void Postfix(SceneTransition __instance,Vector2? __state)
        {
            if(__state.HasValue)__instance.playerStorage.initialValue=__state.Value;
        }
    }

    internal sealed partial class Session
    {
        internal bool boarding;
        Parcel ticket;
        bool paid;
        bool StillHere => running && !closed && !disconnected;

        internal IEnumerator Board(IslandTicket boat,int price)
        {
            boarding=true;
            var rider=hero;
            bool moving=rider.canMove;
            rider.canMove=false;
            try
            {
                // Finish any other spending first. Only this answer can put us on the boat.
                if(!pending && Unpaid())Scan(true);
                while(StillHere && pending && boat)yield return null;
                if(!StillHere || !boat || ChangingDay || leavingFarm || SceneTransition.transitionInProgress)yield break;
                var dock=boat.sceneinfo.entrance;
                ticket=new Parcel{op="change",key="ferry",area=boat.sceneinfo.sceneName,
                    count=native.Clock.days,x=dock.x,y=dock.y,
                    rows=new Dictionary<int,string>{{Native.money,Wire.Json(new {amount=-price})}},
                    previous=new Dictionary<int,long>()};
                paid=false;
                Action(ticket);
                while(StillHere && ticket!=null && boat)yield return null;
            }
            finally
            {
                boarding=false;
                ticket=null;
                if(moving && rider && rider==hero && Plugin.Current==this)rider.canMove=true;
            }
            if(paid && StillHere && boat && !ChangingDay && !leavingFarm)boat.SelectMoonIsland();
        }

        void FareAnswer(Parcel m)
        {
            if(ticket==null || m.seq!=ticket.seq)return;
            paid=m.name==null;
            // A last scan during the fade mustn't put us back on the mainland.
            if(paid)native.ReturnTo(ticket.area,new Vector2(ticket.x,ticket.y));
            ticket=null;
        }
    }
}
