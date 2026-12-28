using System.Collections;
using System.Collections.Generic;
using HarmonyLib;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        readonly HashSet<string> finished=new HashSet<string>();
        internal long round;
        internal bool confirmed;
        bool counting;

        internal int Done {get; private set;}
        internal int Total {get; private set;}
        internal bool Waiting => counting && confirmed && Done<Total;
        internal bool CanForce => Hosting && Waiting && Now>=forceAt;
        const float longestReport=30; // seconds
        float forceAt=float.PositiveInfinity; // when the host can stop waiting
        string stillReading;

        internal string WaitingFor()
        {
            string who=string.IsNullOrEmpty(stillReading)?$"{Done}/{Total} Waiting for players...":"Waiting for "+stillReading;
            int left=UnityEngine.Mathf.CeilToInt(UnityEngine.Mathf.Min(forceAt-Now,longestReport+1));
            if(left<=0 || left>longestReport)return who;
            return who+"\n"+(Hosting?"You":"The host")+" can start the day in "+left+" s";
        }

        static string Names(List<string> names)
        {
            const int shown=3;
            if(names.Count<=shown)return string.Join(", ",names);
            return string.Join(", ",names.GetRange(0,shown))+" and "+(names.Count-shown)+" more";
        }

        void StartRollCall()
        {
            round++;
            counting=true;
            confirmed=false;
            finished.Clear();
            stillReading=null;
            forceAt=float.PositiveInfinity;
            Done=0;
            Total=people.Count;
            Broadcast(new Parcel{op="day",seq=round,pose=Total,count=Today+1,time=clock.Hours});
        }

        [FromHost("day",needsFarm:true)]
        void StartSummary(Parcel m)
        {
            if(m.seq<=round)return;
            round=m.seq;
            counting=true;
            confirmed=false;
            stillReading=null;
            forceAt=float.PositiveInfinity;
            Done=0;
            Total=m.pose;
            reportDay=m.count;
            LeaveBed(m.time);
            if(m.time<8f){startingDay=true;HoldForHost();return;}
            Morning();
        }

        void GuestFinished()
        {
            if(confirmed)return;
            confirmed=true;
            HoldForHost();
            AskHost(new Parcel{op="nextDay",seq=round});
        }

        [FromGuest("nextDay")]
        void ReadNextDay(string who,Parcel m)
        {
            if(counting && m.seq==round && finished.Add(who))Tally();
        }

        void LeftSummary(string who)
        {
            if(!counting)return;
            finished.Remove(who);
            Tally();
        }

        void Tally()
        {
            Done=finished.Count;
            Total=people.Count;
            var left=new List<string>();
            foreach(var pair in people)
                if(!finished.Contains(pair.Key))left.Add(pair.Value.name);
            stillReading=Names(left);
            Broadcast(new Parcel{op="tally",seq=round,count=Done,pose=Total,data=stillReading,time=confirmed?forceAt-Now:-1});
        }

        [FromHost("tally",needsFarm:true)]
        void ReadTally(Parcel m)
        {
            if(!counting || m.seq!=round)return;
            Done=m.count;
            Total=m.pose;
            stillReading=m.data;
            if(m.time>0)forceAt=Now+m.time;
            if(Done==Total && ReadingSummary && !confirmed)
            {
                var panel=summary.GetComponent<DayUpdater>();
                panel.StartCoroutine(panel.CloseAll());
            }
        }

        internal bool HostSummary(DayUpdater panel) =>
            Hosting && counting && clock && clock.DayUpdater==panel.gameObject;

        internal IEnumerator CloseAfterGuests(IEnumerator close)
        {
            if(confirmed)yield break;
            confirmed=true;
            forceAt=Now+longestReport;
            finished.Add(Me);
            Tally();
            // The game's morning coroutine waits for this panel to close.
            while(Waiting && !closed)yield return null;
            if(!closed)yield return close;
        }

        internal void ForceMorning()
        {
            if(!CanForce)return;
            counting=false;
            Done=Total;
            Broadcast(new Parcel{op="tally",seq=round,count=Total,pose=Total});
        }

        void FinishRollCall()
        {
            counting=false;
            confirmed=false;
            finished.Clear();
        }
    }

    [HarmonyPatch(typeof(DayUpdater),"CloseAll",new System.Type[0])]
    static class NextDay
    {
        static void Postfix(DayUpdater __instance,ref IEnumerator __result)
        {
            var s=Plugin.Current;
            if(s!=null && s.HostSummary(__instance))__result=s.CloseAfterGuests(__result);
        }
    }
}
