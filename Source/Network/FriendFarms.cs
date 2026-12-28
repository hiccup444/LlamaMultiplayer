using System.Collections.Generic;
using System.Linq;
using Steamworks;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        const string noSteam="Open Steam first";
        readonly List<(CSteamID room,string label)> farms=new List<(CSteamID,string)>();
        bool friendList;
        float checkFriends;

        void Friends()=>Friends(true);

        // Friends can start or leave a farm while the list is open.
        void Friends(bool refresh)
        {
            checkFriends=Time.unscaledTime+3;
            var next=new List<(CSteamID room,string label)>();
            var invite=plugin.invites.Pending;
            bool online=SteamManager.Initialized;
            if(online)
            {
                if(invite.IsValid())next.Add((invite,"Accept invite"));
                const EFriendFlags flag=EFriendFlags.k_EFriendFlagImmediate;
                int count=SteamFriends.GetFriendCount(flag);
                var app=SteamUtils.GetAppID();
                for(int i=0;i<count;i++)
                {
                    var friend=SteamFriends.GetFriendByIndex(i,flag);
                    if(!SteamFriends.GetFriendGamePlayed(friend,out var status) || status.m_gameID.AppID()!=app)continue;
                    var room=status.m_steamIDLobby;
                    if(!room.IsValid() || next.Any(f=>f.room==room))continue;
                    if(refresh || !farms.Any(f=>f.room==room))SteamMatchmaking.RequestLobbyData(room);
                    string farm=SteamLink.About(room);
                    next.Add((room,SteamFriends.GetFriendPersonaName(friend)+(farm==null?"":" | "+farm)));
                }
            }
            string heading=!online?noSteam:next.Count==0?"No farms visible. Is the host online?":"Friends playing";
            if(!refresh && heading==title && next.SequenceEqual(farms))return;
            ShowFarms(heading,next,invite);
        }

        void ShowFarms(string heading,List<(CSteamID room,string label)> next,CSteamID invite)
        {
            int at=KeepSelection(next,out bool more);
            int shown=more?Mathf.Min(page,(next.Count+1)/perPage):at/perPage;
            farms.Clear();
            farms.AddRange(next);
            Begin(heading,Main);
            friendList=true;
            foreach(var farm in farms)
                Option(farm.label,()=>{
                    if(farm.room==invite && plugin.invites.Pending!=invite)Friends();
                    else plugin.Join(farm.room);
                });
            Option("Refresh",Friends);
            Option("Back",back);
            page=shown;
            Show();
            Focus(more?rows.Count-1:at%perPage);
        }

        int KeepSelection(List<(CSteamID room,string label)> next,out bool more)
        {
            more=false;
            if(!open || !friendList)return 0;

            // The last page can be just Back and More.
            if(choices.Count>perPage && focus==rows.Count-1)
            {
                more=next.Count+2>perPage;
                if(!more)openedFrame=Time.frameCount;
                return next.Count+1;
            }

            int index=page*perPage+focus;
            if(index>=farms.Count)return next.Count+(index==farms.Count+1?1:0);
            int moved=next.FindIndex(f=>f.room==farms[index].room);
            if(moved>=0)return moved;

            // The farm closed. Land on Refresh and let this press go.
            openedFrame=Time.frameCount;
            return next.Count;
        }
    }
}
