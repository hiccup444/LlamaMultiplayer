using System;
using UnityEngine;

namespace LlamaCoop
{
    // A guest who loses the connection goes back to the title screen and keeps trying the same farm.
    // Joining gets a clean copy of the farm, so nothing the host already accepted is sent twice.
    internal sealed class Rejoin
    {
        const float between=5,giveUp=120,settled=30; // seconds
        readonly Plugin plugin;
        Action join;
        string farm;
        float next,until,back=float.NegativeInfinity;
        bool waiting,trying;

        internal Rejoin(Plugin plugin){this.plugin=plugin;}

        internal bool Waiting => waiting;

        internal void Remember(Action again)
        {
            if(!trying)Stop();
            join=again;
        }

        // The session ended because of the connection, and not because the host wanted it to.
        internal void Lost(string name)
        {
            // Failing again right after getting back in won't fix itself.
            if(join==null || Time.unscaledTime-back<settled)return;
            farm=name;
            waiting=true;
            next=Time.unscaledTime+1;
            until=Time.unscaledTime+giveUp;
            Application.runInBackground=true; // or it only tries again once they click the window
        }

        // A try didn't work. "again" is false when the host said no.
        internal void Failed(bool again)
        {
            if(!trying)return;
            trying=false;
            if(!again){Stop();return;}
            next=Time.unscaledTime+between;
            Application.runInBackground=true;
        }

        internal void Joined()
        {
            if(!waiting)return;
            Stop();
            back=Time.unscaledTime;
            plugin.Note("You're back. Check the last thing you did before losing the connection.");
        }

        internal void Stop()
        {
            if(waiting && Plugin.Current==null)Application.runInBackground=plugin.background;
            waiting=trying=false;
        }

        internal void Try()
        {
            if(join==null || Plugin.Current!=null)return;
            waiting=trying=true;
            join();
        }

        internal void Tick()
        {
            if(!waiting || Plugin.Current!=null || !plugin.menu)return;
            if(Time.unscaledTime<until && Time.unscaledTime>=next)Try();
            else if(!plugin.ui.open)plugin.ui.LostConnection(farm);
        }
    }
}
