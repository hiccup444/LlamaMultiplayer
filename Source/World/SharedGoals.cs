using System;
using System.Linq;
using HarmonyLib;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const string townDone="OldTownRepairs";
        const float settleTime=3; // one person finishing normally arrives well before this
        float checkGoals=1;
        bool goalMissed;
        int midtownChecks;

        internal void GoalsChanged()
        {
            if(checkGoals==0)checkGoals=Now+settleTime;
        }

        // Every prize is found, but nobody has been paid for the quest.
        internal static bool PrizesOwed(Quests jobs,ObjectRetrievalStatuses flags) =>
            QuestController.HiddenPrizesFound(flags)>=QuestController.HiddenPrizes.Length &&
            jobs.curQuests.Any(q=>q!=null && q.id==QuestController.HiddenPrizesQuestId && !q.completed);

        // The game checks for the last repair or prize on the PC that got it. When two people finish at once, neither sees it.
        void CheckGoals()
        {
            if(checkGoals==0 || Now<checkGoals || pending || paused || SceneTransition.transitionInProgress)return;
            var quests=SceneLookup.One<QuestController>();
            if(!quests)return;
            checkGoals=0;
            var flags=(ObjectRetrievalStatuses)native.game.objects[Native.flags];
            bool Done(string id) => flags.HasStatus(id) && !flags.GetStatus(id);
            bool prizes=PrizesOwed(Jobs,flags);
            bool town=Done("DeclanTownRepairs") && !Done(townDone) && AllRepaired(flags);
            // One farmer's vote can pass just before another's fails.
            bool support=Done("DeclanTownRepairs") && Jobs.curQuests.Any(q=>q!=null && q.id=="OldTownSupport" && !q.completed);
            bool step=MissedStep(flags,out var done,out var next);
            if(step && people.Values.Any(p=>p.watching))
            {
                // They'll get it at the end of the scene.
                checkGoals=Now+settleTime;
                step=false;
            }
            // The last flag may have only just arrived, with its reward still on the way.
            bool wait=(prizes || town || support || step) && !goalMissed;
            goalMissed=wait;
            if(wait)
            {
                checkGoals=Now+settleTime;
                return;
            }
            // This needs a best friend, and the first person to get there may not have one.
            if(Done("midtown") && !Jobs.curQuests.Any(q=>q!=null && q.id=="MidtownFriend"))
            {
                // The visitor gets it first, then the host.
                if(++midtownChecks<(Hosting?2:4))
                {
                    checkGoals=Now+settleTime;
                    goalMissed=true;
                    return;
                }
                quests.AddQuestFromDictionary("MidtownFriend");
                Touch(Native.jobs);
            }
            if(prizes)quests.CompleteQuest(QuestController.HiddenPrizesQuestId);
            if(step)FinishStep(quests,flags,done,next);
            if(support)quests.CompleteQuest("OldTownSupport");
            if(town)
            {
                flags.SetStatus(townDone);
                quests.CompleteQuest(townDone);
                var scenes=SceneLookup.One<TimelineController>();
                if(scenes)scenes.StartTownRepairCompletion();
            }
            if(!prizes && !town && !support && !step)return;
            Touch(Native.jobs);
            Touch(Native.money);
        }

        static bool AllRepaired(ObjectRetrievalStatuses flags)
        {
            var repairs=flags.status.Where(f=>f.id!=null && (f.id=="OldTownApartment" ||
                f.id.StartsWith("OldTownPit",StringComparison.Ordinal) || f.id.StartsWith("OldTownFence",StringComparison.Ordinal))).ToList();
            return repairs.Count>0 && repairs.All(f=>!f.value);
        }
    }

    // Each time an area loads, the game marks a full set of prizes as finished without paying for it.
    [HarmonyPatch(typeof(QuestController),"CatchUpHiddenPrizesQuest")]
    static class PrizeReward
    {
        static bool Prefix(QuestController __instance)
        {
            var jobs=__instance.availableQuests;
            var flags=Quests.townRepairStatuses;
            return Plugin.Current==null || jobs==null || jobs.curQuests==null || !flags || !Session.PrizesOwed(jobs,flags);
        }
    }
}
