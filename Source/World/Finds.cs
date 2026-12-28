using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Hidden prizes and other one-time finds clear a flag and give an item in the same frame.
    // The host checks the flag, or two people finding one at the same time would both keep it.
    internal sealed class Finds
    {
        readonly List<string> cleared=new List<string>();
        List<string> claimed=new List<string>();
        int clearedAt=-1,itemAt=-1;

        internal void Cleared(string id)
        {
            if(id.StartsWith(QuestEdits.letterCue,StringComparison.Ordinal))return;
            if(Time.frameCount==itemAt){claimed.Add(id);return;}
            if(Time.frameCount!=clearedAt)cleared.Clear();
            clearedAt=Time.frameCount;
            cleared.Add(id);
        }

        internal void GotItem()
        {
            itemAt=Time.frameCount;
            if(clearedAt==itemAt)claimed.AddRange(cleared);
            cleared.Clear();
        }

        internal void Forget() => claimed.Clear();

        internal List<string> Take()
        {
            if(claimed.Count==0)return null;
            var list=claimed;
            claimed=new List<string>();
            return list;
        }

        internal static bool Taken(ObjectRetrievalStatuses flags,List<string> ids)
        {
            if(ids==null)return false;
            foreach(string id in ids)
                if(id!=null && flags.HasStatus(id) && !flags.GetStatus(id))return true;
            return false;
        }

        [HarmonyPatch(typeof(Inventory),"AddItem")]
        static class Added
        {
            static void Postfix(Inventory __instance)
            {
                var s=Plugin.Current;
                if(s?.running==true && !s.Hosting && s.native.Bag==__instance)s.finds.GotItem();
            }
        }
    }
}
