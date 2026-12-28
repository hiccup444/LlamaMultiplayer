using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    sealed class QuestBoard
    {
        string original,shared;

        // Opening the list checks the current bag, not the whole farm.
        static string Clean(JObject board)
        {
            foreach(var q in board["curQuests"])
            {
                q["pinned"]=false;
                if(!(bool)q["storyline"] && !(bool)q["redeemed"])q["completed"]=false;
            }
            return Native.Compact(board);
        }

        internal string Capture(string json)
        {
            if(original==json)return shared;
            shared=Clean(JObject.Parse(json));
            original=json;
            return shared;
        }

        internal static void Import(Farm farm)
        {
            var data=JObject.Parse(farm.shared[Native.jobs]);
            var owner=farm.players[farm.host];
            if(owner.pins==null)
                owner.pins=data["curQuests"].Where(x=>(bool)x["pinned"]).Select(x=>(string)x["id"]).ToArray();
            farm.shared[Native.jobs]=Clean(data);
        }

        internal static string WithPins(string json,string[] pins)
        {
            var board=JObject.Parse(json);
            foreach(var q in board["curQuests"])
                q["pinned"]=(bool)q["accepted"] && !(bool)q["redeemed"] && pins.Contains((string)q["id"]);
            return Native.Compact(board);
        }

        internal static void Apply(Quests board,string json)
        {
            var data=JObject.Parse(json);
            var old=new Dictionary<string,Quest>();
            foreach(var job in board.curQuests)if(!old.ContainsKey(job.id))old.Add(job.id,job);
            var result=new List<Quest>();
            foreach(var item in data["curQuests"])
            {
                var id=(string)item["id"];
                if(!old.TryGetValue(id,out var q))q=new Quest();
                else old.Remove(id);
                bool pinned=q.pinned,done=q.completed && !q.redeemed;
                JsonUtility.FromJsonOverwrite(Native.Compact(item),q);
                q.pinned=pinned && q.accepted && !q.redeemed;
                if(!q.storyline && !q.redeemed)q.completed=done;
                q.ApplyLoc();
                result.Add(q);
            }
            board.curQuests=result.ToArray();
            board.lastGeneratedDay=(int)data["lastGeneratedDay"];
        }

        internal static void Refresh(Quests board)
        {
            foreach(var todo in UnityEngine.Object.FindObjectsByType<ToDos>(FindObjectsSortMode.None))
                if(todo.quests==board && todo.isActiveAndEnabled)todo.SetUpList();
            foreach(var page in UnityEngine.Object.FindObjectsByType<QuestInformation>(FindObjectsSortMode.None))
            {
                if(!page.isActiveAndEnabled || page.availableQuests!=board || !page.questView.activeInHierarchy)continue;
                var list=page.questView.GetComponent<QuestList>();
                if(!list || list.quests!=board)continue;
                string selected=page.questDisplay.activeSelf?page.quest?.id:null;
                int index=list.curHighlightedItem;
                string focus=index>=0 && index<list.filteredQuests?.Length ? list.filteredQuests[index].id : null;
                list.Clear();
                list.curHighlightedItem=0;
                list.PopulateList();
                if(!list.settingsMenu && list.listObjects.Count>0)list.TurnOffItem(0);
                int next=System.Array.FindIndex(list.filteredQuests,q=>q.id==focus);
                list.curHighlightedItem=next>=0?next:Mathf.Clamp(index,0,Mathf.Max(0,list.listObjects.Count-1));
                if(list.update && list.listObjects.Count>0)list.TurnOnItem(list.curHighlightedItem);
                if(selected==null)continue;
                var job=list.filteredQuests.FirstOrDefault(q=>q.id==selected);
                if(job!=null)page.DisplayQuest(job);
                else
                {
                    page.quest=null;
                    page.questDisplay.SetActive(false);
                    if(page.buttonSet)page.buttonSet.Unsubscribe();
                    if(!list.update && !list.settingsMenu)list.SubscribeToArrowsToNavigate();
                }
            }
        }
    }
}
