namespace LlamaCoop
{
    internal sealed class SaveReceipts
    {
        readonly Session session;
        internal SaveReceipts(Session session)
        {
            this.session=session;
            lastSaved=session.saves.saved;
        }

        bool saveRequested,saveScanned;
        long lastRequest;
        float deferredSave,savedAt=-1;
        long lastSaved;

        // Goes after "Save farm" in the menu.
        internal string Age
        {
            get
            {
                if(!session.Hosting)return "";
                if(session.saves.failing)return " | Couldn't save";
                if(savedAt<0)return "";
                int minutes=(int)((session.Now-savedAt)/60);
                return " | Saved "+(minutes==0?"just now":minutes+" min ago");
            }
        }

        internal void RequestSave(SettingsMenu menu=null)
        {
            if(!session.running || session.leavingFarm || session.startingDay || session.skipping || saveRequested)return;
            if(!menu && !SaveRequest.Allowed(Native.Find<SettingsMenu>(),session))
            {
                session.plugin.Note("You can't save here.");
                return;
            }
            lastRequest++;
            saveRequested=true;
            SendSave();
        }

        void SendSave()
        {
            if(session.pending || session.area==null || session.startingDay || session.skipping)return;
            if(!saveScanned)
            {
                saveScanned=true;
                session.Scan(true);
            }
            if(session.pending || !saveRequested)return;
            saveRequested=saveScanned=false;
            session.AskHost(new Parcel{op="save",seq=lastRequest});
            session.plugin.Note(session.Hosting?"Saving farm...":"Asked the host to save the farm.");
        }

        [FromGuest("save")]
        void SaveFor(string who,Parcel m)
        {
            var player=session.people[who];
            player.saveRequest=m.seq;
            // A write already underway can't include this request.
            player.receipt=session.saves.queued+1;
            if(session.Now>=player.saveAt && !session.startingDay && !session.skipping)
            {
                session.Save();
                player.saveAt=session.Now+10;
            }
            else if(deferredSave==0 || player.saveAt<deferredSave)
                deferredSave=System.Math.Max(session.Now,player.saveAt);
        }

        [FromHost("saved")]
        void Saved(Parcel m)
        {
            if(m.seq==lastRequest && !saveRequested)session.plugin.Note("Farm saved.");
        }

        // A refused change also cancels the save that was waiting on it.
        internal void Cancel()
        {
            saveRequested=saveScanned=false;
            lastRequest++;
        }

        internal void Check()
        {
            if(saveRequested && !session.pending)SendSave();
            if(!session.Hosting)return;
            if(session.saves.saved>lastSaved)
            {
                lastSaved=session.saves.saved;
                savedAt=session.Now;
            }
            if(deferredSave>0 && session.Now>=deferredSave && !session.startingDay && !session.skipping)
            {
                deferredSave=0;
                foreach(var player in session.people.Values)
                {
                    if(player.receipt<=session.saves.queued)continue;
                    session.Save();
                    player.saveAt=session.Now+10;
                    break;
                }
            }
            foreach(var pair in session.people)
            {
                var player=pair.Value;
                if(player.receipt==0 || player.receipt>session.saves.saved)continue;
                player.receipt=0;
                session.Tell(pair.Key,new Parcel{op="saved",seq=player.saveRequest});
            }
        }
    }
}
