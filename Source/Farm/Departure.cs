namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal bool leavingFarm;
        bool hostClosed,exitScanned,exitSent,exitConfirmed;
        float exitDeadline;
        const string closedNotice="The host closed the farm.";

        internal void LeaveFarm()
        {
            if(leavingFarm)return;
            if(!running){plugin.End(true);return;}
            leavingFarm=true;
            Cooking.Finish();
            exitDeadline=Now+15;
            plugin.ui.Hide();
            plugin.Note("Finishing up on the farm...");
            if(Hosting)Broadcast(new Parcel{op="closing"});
        }

        [FromHost("closing")]
        void FarmClosing(Parcel m)
        {
            hostClosed=true;
            bool loading=!running;
            LeaveFarm();
            if(loading)plugin.Note(closedNotice);
        }

        [FromHost("left")]
        void ConfirmExit(Parcel m)
        {
            if(leavingFarm && m.token==token)exitConfirmed=true;
        }

        void FinishExit()
        {
            if(exitConfirmed || Hosting && people.Count==1 || Now>=exitDeadline)
            {
                if(!exitConfirmed && Now>=exitDeadline)plugin.Note("Connection timed out. Check the last changes when you rejoin.");
                plugin.End(true);
                if(hostClosed && exitConfirmed)plugin.Note(closedNotice);
                return;
            }
            if(!Hosting && !pending && !exitSent)
            {
                if(!exitScanned)
                {
                    exitScanned=true;
                    Scan(true);
                    if(pending)return;
                }
                AskHost(new Parcel{op="leave"});
                exitSent=true;
            }
        }
    }
}
