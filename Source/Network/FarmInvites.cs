using System;
using System.Globalization;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LlamaCoop
{
    internal sealed class FarmInvites
    {
        readonly Plugin plugin;
        Callback<GameLobbyJoinRequested_t> accepted;
        CSteamID room;
        float until;
        bool onLaunch;

        internal FarmInvites(Plugin plugin){this.plugin=plugin;}
        internal void Close()=>accepted?.Dispose();

        // Steam starts the game with a lobby number if it wasn't running yet.
        internal static CSteamID FromLaunch(string[] args)
        {
            for(int i=0;i+1<args.Length;i++)
            {
                if(args[i].Trim('"')!="+connect_lobby")continue;
                if(!ulong.TryParse(args[i+1].Trim('"'),NumberStyles.None,CultureInfo.InvariantCulture,out var number))continue;
                var id=new CSteamID(number);
                if(id.IsValid() && id.IsLobby())return id;
            }
            return default;
        }

        internal CSteamID Pending => Time.realtimeSinceStartup<until?room:default;

        internal void Clear()
        {
            room=default;
            onLaunch=false;
        }

        internal void Accept(CSteamID lobby,bool launch=false)
        {
            if(!lobby.IsValid() || !lobby.IsLobby())return;
            if(Plugin.Current?.link is SteamLink link && (link.room==lobby || link.joining==lobby))return;
            room=lobby;
            until=Time.realtimeSinceStartup+300;
            onLaunch=launch || AtTitle();
            if(onLaunch)plugin.rejoin.Stop();
            else plugin.Note("Open Multiplayer > Join at the main menu to accept the invite.");
        }

        bool AtTitle()
        {
            var menu=plugin.menu;
            return Plugin.Current==null && !plugin.Creating && menu && !menu.gameObject.activeInHierarchy &&
                !menu.birthModal.activeInHierarchy && SceneManager.GetActiveScene().name=="MainMenu";
        }

        internal void Tick()
        {
            if(accepted==null && SteamManager.Initialized)
            {
                accepted=Callback<GameLobbyJoinRequested_t>.Create(e=>Accept(e.m_steamIDLobby));
                var id=FromLaunch(Environment.GetCommandLineArgs());
                if(!id.IsValid() && SteamApps.GetLaunchCommandLine(out var args,4096)>0)
                    id=FromLaunch(args.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
                if(id.IsValid())Accept(id,true);
            }
            if(!room.IsValid())return;
            if(!Pending.IsValid()){Clear();return;}
            if(!onLaunch || !plugin.menu || plugin.ui.Starting)return;
            // Never take someone out of a farm or out of character creation.
            if(AtTitle() && plugin.ui.OnSign)plugin.Join(room);
            else onLaunch=false;
        }
    }
}
