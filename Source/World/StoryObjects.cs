using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        // Only the player in the conversation gets UpdatePaths.
        internal void CheckSchedule(string id)
        {
            if(native.scheduleFlags.Contains(id))schedules=true;
        }
    }

    // Most scenery reads its flag once, in Start. Scenery.cs registers how each kind changes later.
    static class StoryObjects
    {
        struct Watcher
        {
            internal Component item;
            internal bool local;
            internal Action<bool> show;
        }

        static readonly Dictionary<string,List<Watcher>> watched=new Dictionary<string,List<Watcher>>();

        // Use local when the game leaves the object alone for the player who changed the flag.
        internal static void Watch(Component item,string id,Action<bool> show,bool local=false)
        {
            if(Plugin.Current==null || string.IsNullOrEmpty(id))return;
            if(!watched.TryGetValue(id,out var list))watched[id]=list=new List<Watcher>();
            list.RemoveAll(w=>!w.item || w.item==item);
            list.Add(new Watcher{item=item,local=local,show=show});
        }

        static void Show(string id,bool value,bool local)
        {
            if(id==null || !watched.TryGetValue(id,out var list))return;
            foreach(var watcher in list.ToArray())
                if(watcher.item && (watcher.local || !local))watcher.show(value);
        }

        // The game writes a flag without a name for things that don't have one, like a bush someone planted.
        // The second one would look like it was already found.
        [HarmonyPatch(typeof(ObjectRetrievalStatuses),"SetStatus")]
        static class Unnamed
        {
            [HarmonyPriority(Priority.First)]
            static bool Prefix(string id) => !string.IsNullOrEmpty(id) || Plugin.Current?.running!=true;
        }

        [HarmonyPatch(typeof(ObjectRetrievalStatuses),"SetStatus")]
        static class Changed
        {
            static void Prefix(ObjectRetrievalStatuses __instance,string id,bool newStatus,out bool __state)=>__state=__instance.HasStatus(id)?__instance.GetStatus(id):!newStatus;

            static void Postfix(ObjectRetrievalStatuses __instance,string id,bool newStatus,bool __state)
            {
                var s=Plugin.Current;
                if(s?.running!=true || string.IsNullOrEmpty(id) || s.native.game.objects[Native.flags]!=__instance)return;
                s.Touch(Native.flags);
                if(__state==newStatus)return;
                s.CheckSchedule(id);
                if(!newStatus && !s.Hosting)s.finds.Cleared(id);
                Show(id,newStatus,true);
            }
        }

        static Dictionary<string,bool> Values(ObjectRetrievalStatuses flags)
        {
            var values=new Dictionary<string,bool>(flags.status.Count);
            // The game reads the first copy of a repeated flag.
            foreach(var flag in flags.status)
                if(flag.id!=null && !values.ContainsKey(flag.id))values.Add(flag.id,flag.value);
            return values;
        }

        internal static void Apply(ObjectRetrievalStatuses flags,string json)
        {
            var before=Values(flags);
            JsonUtility.FromJsonOverwrite(json,flags);
            Plugin.Current?.GoalsChanged();
            foreach(var flag in Values(flags))
            {
                // A new barn's door flag may arrive before this copy has one.
                if(before.TryGetValue(flag.Key,out bool old) && old==flag.Value)continue;
                Plugin.Current?.CheckSchedule(flag.Key);
                if(!SceneTransition.transitionInProgress)Show(flag.Key,flag.Value,false);
            }
        }
    }
}
