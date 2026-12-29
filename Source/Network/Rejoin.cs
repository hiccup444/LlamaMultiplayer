using System;
using UnityEngine;

namespace LlamaCoop
{
    // Rejoining reloads the farm. Replaying purchases could charge someone twice.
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

        internal void Lost(string name)
        {
            // Don't loop if we disconnect again straight away.
            if(join==null || Time.unscaledTime-back<settled)return;
            farm=name;
            waiting=true;
            next=Time.unscaledTime+1;
            until=Time.unscaledTime+giveUp;
            Application.runInBackground=true; // keep trying while the game is in the background
        }

        // A refusal from the host ends the retries.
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
