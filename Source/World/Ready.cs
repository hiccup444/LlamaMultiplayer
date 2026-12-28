using System.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        bool morningRequested;
        Parcel readyVote;
        bool readyScanned;

        internal int Today => native.Clock.days;

        void CancelReady()
        {
            if (InBed && readyVote != null) GetUp();
            readyVote = null;
        }

        internal void SetReady(bool ready,int day)
        {
            if(leavingFarm || readyVote!=null)return;
            if(ready && paused){plugin.Note("Resume the farm first.");return;}
            if(startingDay || skipping || day!=Today){plugin.Note("The day has changed.");return;}
            readyScanned=false;
            readyVote=new Parcel{op="ready",seq=++bedRequest,count=day,pose=ready?1:0};
            if(!ready)
            {
                var cancel=readyVote;
                readyVote=null;
                AskHost(cancel);
                return;
            }
            SendReady();
        }

        void SendReady()
        {
            if(pending || readyVote==null)return;
            if(leavingFarm || startingDay || skipping || readyVote.count!=Today){readyVote=null;return;}
            if(!readyScanned){readyScanned=true;Scan(true);}
            if(pending || readyVote==null)return;
            var vote=readyVote;
            readyVote=null;
            AskHost(vote);
        }

        internal static bool RecordVote(Member player,Parcel vote,int day)
        {
            if(vote.count!=day || player.ready==(vote.pose==1))return false;
            player.ready=vote.pose==1;
            return true;
        }

        [FromGuest("ready")]
        void Ready(string who,Parcel vote)
        {
            if(skipping || startingDay || vote.pose==1 && (paused || !clock || people[who].watching || vote.count!=Today))
            {
                Tell(who,new Parcel{op="bedDenied",seq=vote.seq});
                return;
            }
            bool first=!people.Values.Any(p=>p.ready);
            if(!RecordVote(people[who],vote,Today))return;
            if(first)WentToBed(who,people[who]);
            Roster();
            CheckMorning();
        }

        // Only the first one, so nobody gets a message for each of eight people.
        void WentToBed(string who,Member farmer)
        {
            if(who!=Me && !Watching)plugin.Note(farmer.name+" went to bed.");
        }

        [FromHost("bedDenied")]
        void BedDenied(Parcel m)
        {
            if(m.seq==bedRequest)LeaveBed();
        }
    }
}
