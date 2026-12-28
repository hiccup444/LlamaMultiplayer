using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    sealed class RequestBoard
    {
        string original,shared;

        internal string Capture(string json)
        {
            if(original==json)return shared;
            var data=JObject.Parse(json);
            foreach(var card in data["requests"])card["pinned"]=false;
            string clean=Native.Compact(data);
            // Opening the list moves pinned cards to the front.
            if(shared==null || QuestEdits.Changes(Native.requests,shared,clean)!=null)shared=clean;
            original=json;
            return shared;
        }

        internal void Import(Farm farm)
        {
            var json=farm.shared[Native.requests];
            var owner=farm.players[farm.host];
            if(owner.requests==null)
                owner.requests=JObject.Parse(json)["requests"].Where(r=>(bool?)r["pinned"]==true).Select(r=>(int)r["id"]).ToArray();
            farm.shared[Native.requests]=Capture(json);
        }

        internal static string WithPins(string json,int[] pins)
        {
            var data=JObject.Parse(json);
            foreach(var card in data["requests"])card["pinned"]=pins.Contains((int)card["id"]);
            return Native.Compact(data);
        }

        internal static void Apply(AdoptionRequests board,string json)
        {
            var pins=board.requests.Where(r=>r.pinned).Select(r=>r.id).ToArray();
            // Open pages keep their card, so load each one into the card with the same number.
            var old=board.requests;
            board.requests=new AdoptionRequest[0];
            JsonUtility.FromJsonOverwrite(json,board);
            for(int i=0;i<board.requests.Length;i++)
            {
                var card=old.FirstOrDefault(r=>r.id==board.requests[i].id);
                if(card!=null)
                {
                    JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(board.requests[i]),card);
                    board.requests[i]=card;
                }
                board.requests[i].pinned=pins.Contains(board.requests[i].id);
            }
            Coats.Cards(board,json);
        }

        internal static bool Refresh(AdoptionRequests board)
        {
            bool retry=false;
            Object.FindFirstObjectByType<AdoptionSign>()?.checkAlert();
            foreach(var page in Object.FindObjectsByType<AdoptionInformation>(FindObjectsSortMode.None))
            {
                if(page.adoptionRequests!=board || !page.adoptionView || !page.adoptionView.activeInHierarchy)continue;
                if(page.confirmationModal && page.confirmationModal.activeInHierarchy){retry=true;continue;}
                var list=page.adoptionView.GetComponent<AdoptionList>();
                var selected=page.selectedAdoption;
                var keep=selected!=null?board.requests.FirstOrDefault(r=>r.id==selected.id):null;
                if(!page.settingsMenu && selected!=null && keep==null)
                {
                    page.UnsubscribeViews();
                    page.selectedAdoption=null;
                    page.ResetAboutTab();
                    page.updateList();
                    continue;
                }
                list.Clear();
                list.curHighlightedItem=0;
                list.PopulateList();
                if(keep==null)continue;
                if(!page.settingsMenu)list.TurnOffItem(0);
                list.SetCurHighlightedItem(keep);
                if(list.update)list.TurnOnItem(list.curHighlightedItem);
                page.selectedAdoption=keep;
            }
            return retry;
        }
    }

    internal sealed partial class Session
    {
        AdoptionRequests Requests => (AdoptionRequests)native.game.objects[Native.requests];
        int[] requestPins;
        internal bool redrawRequests;
        float checkRequests;

        void CheckRequestPins()
        {
            int count=0;
            foreach(var card in Requests.requests)
            {
                if(!card.pinned)continue;
                if(requestPins==null || !requestPins.Contains(card.id)){count=-1;break;}
                count++;
            }
            if(count==requestPins?.Length)return;
            requestPins=Requests.requests.Where(r=>r.pinned).Select(r=>r.id).ToArray();
            AskHost(new Parcel{op="pins",pose=1,data=Wire.Json(requestPins)});
        }

        void RefreshRequests()
        {
            if(!redrawRequests || Now<checkRequests)return;
            redrawRequests=false;
            checkRequests=Now+.25f;
            redrawRequests=RequestBoard.Refresh(Requests);
        }
    }

    [HarmonyPatch(typeof(AdoptionRequests),"SetPinned")]
    static class PinRequest
    {
        static void Postfix() => Plugin.Current?.Touch(Native.requests);
    }

    [HarmonyPatch(typeof(AdoptionInformation),"adoptAnimal")]
    static class ConfirmAdoption
    {
        static void Postfix(AdoptionInformation __instance,Animal __0)
        {
            var session=Plugin.Current;
            if(session==null || !session.running)return;
            var page=__instance;
            var request=page.selectedAdoption;
            var pet=__0;
            var modal=page.confirmationModal.GetComponent<Confirmation>();
            var confirm=modal.confirmFunction;
            if(confirm==null || pet==null || request==null)return;
            var cancel=modal.cancelFunction;
            bool expecting=pet.pregnant;
            int price=pet.GetSaleValue();
            var person=page.characterGroup.Get(request.charId);
            int fee=AdoptionController.AdoptionFee(pet,person,request);
            modal.confirmFunction=()=>{
                if(!page || Plugin.Current!=session || !session.running)return;
                // The card can be replaced while the question is up.
                var card=page.adoptionRequests.requests.FirstOrDefault(r=>r.id==request.id && r.charId==request.charId && !r.completed);
                void Refresh()
                {
                    cancel?.Invoke();
                    if(card!=null && page.selectedAdoption==request && page.isActiveAndEnabled)page.updateSelectedRequest(card);
                    else session.redrawRequests=true;
                }
                if(!page.curAnimals.animalDict.TryGetValue(pet.id,out var current))
                {
                    Refresh();
                    session.plugin.Note("That animal already has a new home.");
                    return;
                }

                if(!session.CanWalk(current) || !PaidOnce.StillAsked(current,expecting,price))
                {
                    Refresh();
                    return;
                }
                var board=Object.FindFirstObjectByType<AdoptionController>();
                if(page.selectedAdoption!=request || card==null || current!=pet || pet.status!=AnimalStatus.ONFARM ||
                    pet.age<0 || !board || !board.MatchesRequest(pet,card) ||
                    fee!=AdoptionController.AdoptionFee(pet,person,card))
                {
                    Refresh();
                    session.plugin.Note("That request or animal changed. Check the board again.");
                    return;
                }
                // Updating the request list can finish a task before the actual goodbye starts.
                if(page.adoptionEvent)session.HoldAdoptionNotices(page.adoptionEvent.canvasController.alert);
                try{confirm();}
                finally{if(!session.adoption)session.ShowAdoptionNotices();}
            };
        }
    }
}
