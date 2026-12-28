using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        Quests Jobs => (Quests)native.game.objects[Native.jobs];
        string[] lastPins;
        internal bool redrawJobs;

        void CheckPins()
        {
            int index=0;
            foreach(var job in Jobs.curQuests)
            {
                if(!job.pinned)continue;
                if(lastPins==null || index>=lastPins.Length || job.id!=lastPins[index]){index=-1;break;}
                index++;
            }
            if(index==lastPins?.Length)return;
            lastPins=Jobs.curQuests.Where(q=>q.pinned).Select(q=>q.id).ToArray();
            AskHost(new Parcel{op="pins",data=Wire.Json(lastPins)});
        }

        [FromGuest("pins")]
        void KeepPins(string who,Parcel m)
        {
            if(m.pose==1)farm.players[who].requests=Wire.Read<int[]>(m.data);
            else farm.players[who].pins=Wire.Read<string[]>(m.data);
        }

        void TickJobs()
        {
            FinishJob();
            if(!redrawJobs && !redrawRequests || SceneTransition.transitionInProgress || Watching || skipping)return;
            try
            {
                RefreshRequests();
                if(!redrawJobs)return;
                redrawJobs=false;
                QuestBoard.Refresh(Jobs);
            }
            catch(Exception e){plugin.Trace("Couldn't refresh the job list. "+e.Message);}
        }
    }

    // The game adds missing tasks whenever an area loads. The host's PC does it for everyone.
    [HarmonyPatch]
    static class DailyQuests
    {
        static IEnumerable<MethodBase> TargetMethods() =>
            new[]{"CatchUpToDate","CatchUpPreMoveHorseQuest","CatchUpMazeGooseQuest","CatchUpMuseumQuests"}.Select(name=>AccessTools.Method(typeof(QuestController),name));

        static bool Prefix() => Plugin.Current?.Hosting!=false;
    }

    // While the farm loads, nobody would hear about a finished job. The list is drawn again right after.
    [HarmonyPatch(typeof(QuestDisplay),"CheckStatus")]
    static class JobsAfterLoading
    {
        static bool Prefix() => Plugin.Current==null || Plugin.Current.running;
    }

    [HarmonyPatch(typeof(Quests),"SetQuestAccepted")]
    static class AcceptJob
    {
        static void Postfix() => Plugin.Current?.Touch(Native.jobs);
    }

    [HarmonyPatch(typeof(Quests),"addQuest")]
    static class NewJob
    {
        static void Postfix() => Plugin.Current?.Touch(Native.jobs);
    }

    [HarmonyPatch(typeof(Quests),"SetPinned")]
    static class PinJob
    {
        static void Postfix() => Plugin.Current?.Touch(Native.jobs);
    }
}
