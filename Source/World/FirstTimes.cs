using System.Collections.Generic;
using HarmonyLib;

namespace LlamaCoop
{
    // Tips and one-time chats that each farmer should see. The host keeps the game's own flag and a guest
    // gets "flag@guest" beside it. A guest with no entry hasn't seen it yet.
    // Movement and map tutorials stay shared since the game's guide lists them for everyone.
    static class FirstTimes
    {
        static readonly HashSet<string> tips=new HashSet<string>
        {
            "petHoldTutorial","strayLoveTip","kitchenRecipeTip","tileUnderGrassTip","mooncakeTutorial",
            "mazeForestRangerIntro","SheaReactedToJakeBreakup","OldTownCompletionMeeting",
            "mailEvt.Divorce" // the letters after it
        };

        static bool PerFarmer(string id) => tips.Contains(id) ||
            id.StartsWith("handheldInstructions.",System.StringComparison.Ordinal) ||
            id.StartsWith("OldTownRepairReaction.",System.StringComparison.Ordinal);

        internal static bool GuestFlag(string id)
        {
            int at=id.IndexOf('@');
            return at>0 && PerFarmer(id.Substring(0,at));
        }

        static bool Personal(ObjectRetrievalStatuses flags,ref string id)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || s.Hosting || id==null || s.native.game.objects[Native.flags]!=flags)return false;
            if(id.IndexOf('@')>=0 || !PerFarmer(id))return false;
            id+="@"+s.Me;
            return true;
        }

        // Grandpa shows the host around a new farm. A guest who's there early would play those scenes on top of that.
        static bool Opening(ObjectRetrievalStatuses flags,string id)
        {
            var s=Plugin.Current;
            return s!=null && !s.Hosting && id!=null && id.StartsWith("startingScene",System.StringComparison.Ordinal) &&
                s.native.game.objects[Native.flags]==flags;
        }

        [HarmonyPatch(typeof(ObjectRetrievalStatuses),"HasStatus")]
        static class Known
        {
            static bool Prefix(ObjectRetrievalStatuses __instance,string id,ref bool __result)
            {
                if(!Personal(__instance,ref id))return true;
                __result=true;
                return false;
            }
        }

        [HarmonyPatch(typeof(ObjectRetrievalStatuses),"GetStatus")]
        static class Unseen
        {
            static bool Prefix(ObjectRetrievalStatuses __instance,string id,ref bool __result)
            {
                if(Opening(__instance,id)){__result=false;return false;}
                if(!Personal(__instance,ref id))return true;
                var entry=__instance.status.Find(x=>x.id==id);
                __result=entry==null || entry.value;
                return false;
            }
        }

        [HarmonyPatch(typeof(ObjectRetrievalStatuses),"SetStatus")]
        static class Seen
        {
            [HarmonyPriority(Priority.First)]
            static void Prefix(ObjectRetrievalStatuses __instance,ref string id)=>Personal(__instance,ref id);
        }
    }
}
