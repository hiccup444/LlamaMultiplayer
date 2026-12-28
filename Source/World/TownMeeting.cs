using HarmonyLib;

namespace LlamaCoop
{
    // Each farmer's meeting counts their own friends. Once anyone's vote passes, a later one can't fail it.
    static class TownMeeting
    {
        static readonly System.Reflection.MethodInfo enable=AccessTools.Method(typeof(TimelineController),"SelectivelyEnableActiveTriggers");

        static bool Settled(TownRepairMeeting meeting)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || !meeting || meeting.IsCompletionMeeting)return false;
            var flags=(ObjectRetrievalStatuses)s.native.game.objects[Native.flags];
            return flags.HasStatus("DeclanTownRepairs") && !flags.GetStatus("DeclanTownRepairs");
        }

        static void Finish(TimelineController scenes,CutsceneGraph graph,Cutscene cutscene)
        {
            if(graph.IsActive(cutscene.type))graph.OnCutsceneFinished(cutscene);
            enable.Invoke(scenes,null);
        }

        [HarmonyPatch(typeof(TimelineController),"OnCutsceneFinished")]
        static class Result
        {
            static bool Prefix(TimelineController __instance,Cutscene cutscene,CutsceneGraph ___cutsceneGraph,TownRepairMeeting ___declanTownRepairsCutsceneTrigger)
            {
                if(cutscene.type!=CutsceneType.DeclanTownRepairs || !Settled(___declanTownRepairsCutsceneTrigger))return true;
                Finish(__instance,___cutsceneGraph,cutscene);
                return false;
            }
        }
    }
}
