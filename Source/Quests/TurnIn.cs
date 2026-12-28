using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        QuestDisplay turnIn;
        string jobId;
        long jobRequest;
        float jobDeadline;
        bool asked,approved,collecting;

        bool Available(Quest quest)
        {
            return quest!=null && !quest.storyline && quest.accepted && !quest.redeemed &&
                quest.expirationDate>=native.Clock.days && !startingDay && !skipping && !paused && !leavingFarm;
        }

        internal bool Submit(QuestDisplay display)
        {
            if(collecting || !running || display.availableQuests!=Jobs)return true;
            var job=display.quest;
            if(job==null || job.redeemed || !Jobs.curQuests.Contains(job))return false;
            if(job.storyline)return true;
            if(jobId!=null || !Available(job) || !job.completed)return false;
            turnIn=display;
            jobId=job.id;
            jobDeadline=Now+8;
            jobRequest++;
            if(!pending)Scan(true);
            return false;
        }

        [FromGuest("askJob")]
        void AskToSubmit(string who,Parcel m)
        {
            var job=Jobs.curQuests.FirstOrDefault(q=>q.id==m.key);
            string reason=null;
            if(!Available(job))reason="That job is no longer available.";
            else foreach(var player in people.Values)
            {
                if(player.job!=m.key || player.jobUntil<=Now)continue;
                reason=player.name+" is turning in that job.";
                break;
            }
            if(reason==null)
            {
                var person=people[who];
                person.job=m.key;
                person.jobTicket=m.seq;
                person.jobUntil=Now+12;
            }
            Tell(who,new Parcel{op="jobReply",key=m.key,seq=m.seq,name=reason});
        }

        [FromGuest("releaseJob")]
        void ReleaseJob(string who,Parcel m)
        {
            if(people[who].jobTicket==m.seq)people[who].job=null;
        }

        [FromHost("jobReply")]
        void JobReply(Parcel m)
        {
            if(jobId!=m.key || jobRequest!=m.seq)return;
            if(m.name==null)approved=true;
            else
            {
                plugin.Note(m.name);
                ClearJob();
            }
        }

        void ClearJob()
        {
            if(asked)AskHost(new Parcel{op="releaseJob",seq=jobRequest});
            turnIn=null;
            jobId=null;
            asked=approved=false;
        }

        void FinishJob()
        {
            if(jobId==null)return;
            if(!turnIn || !turnIn.isActiveAndEnabled || turnIn.quest?.id!=jobId ||
                !Available(turnIn.quest) || !Jobs.curQuests.Contains(turnIn.quest) || SceneTransition.transitionInProgress || Now>=jobDeadline)
            {
                if(Now>=jobDeadline)plugin.Note("The board didn't respond. Try again.");
                ClearJob();
                return;
            }
            if(pending || !BagReady())return;
            if(!asked)
            {
                asked=true;
                AskHost(new Parcel{op="askJob",key=jobId,seq=jobRequest});
            }
            if(!approved)return;

            // The game removes items and shows the reward in the same call.
            collecting=true;
            try
            {
                turnIn.CheckStatus(turnIn.quest);
                if(turnIn.quest.completed)turnIn.submitQuestFunction();
                Scan(true);
            }
            finally
            {
                collecting=false;
                ClearJob();
            }
        }
    }

    [HarmonyPatch(typeof(QuestDisplay),"submitQuestFunction")]
    static class SubmitJob
    {
        static bool Prefix(QuestDisplay __instance) => Plugin.Current?.Submit(__instance)!=false;
    }
}
