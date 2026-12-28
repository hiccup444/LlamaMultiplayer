using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;

namespace LlamaCoop
{
    internal sealed class SteamLink : ILink
    {
        const int channel = 7821;
        internal const string tag = "llama.coop";
        const string about = "farm";
        internal CSteamID room,joining;
        internal bool privateRoom;
        public string Me {get; private set;}
        public string Owner {get; private set;}
        readonly IntPtr[] incoming = new IntPtr[32];
        readonly HashSet<string> members = new HashSet<string>();
        readonly HashSet<string> knocking = new HashSet<string>(); // they wrote before we heard they were in the lobby
        readonly Callback<SteamNetworkingMessagesSessionRequest_t> request;
        readonly Callback<LobbyChatUpdate_t> changes;
        readonly CallResult<LobbyCreated_t> created;
        readonly CallResult<LobbyEnter_t> entered;
        readonly Action ready;
        readonly Action<string,bool> failure; // and whether trying again could help
        readonly Action<string> left;
        bool closed;

        internal SteamLink(Action ready, Action<string,bool> failure, Action<string> left)
        {
            this.ready=ready;
            this.failure=failure;
            this.left=left;
            Me=SteamUser.GetSteamID().ToString();
            created=CallResult<LobbyCreated_t>.Create(Created);
            entered=CallResult<LobbyEnter_t>.Create(Entered);
            request=Callback<SteamNetworkingMessagesSessionRequest_t>.Create(Request);
            changes=Callback<LobbyChatUpdate_t>.Create(Changed);
        }

        internal void Host()
        {
            created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly,8));
        }

        internal void Join(CSteamID id)
        {
            joining=id;
            entered.Set(SteamMatchmaking.JoinLobby(id));
        }

        void Created(LobbyCreated_t result,bool failed)
        {
            if (closed)
            {
                if(!failed && result.m_eResult==EResult.k_EResultOK)SteamMatchmaking.LeaveLobby(new CSteamID(result.m_ulSteamIDLobby));
                return;
            }
            if (failed || result.m_eResult!=EResult.k_EResultOK) {failure("Could not open a Steam lobby.",false);return;}
            room=new CSteamID(result.m_ulSteamIDLobby);
            Owner=Me;
            SteamMatchmaking.SetLobbyData(room,tag,Wire.Version);
            SteamMatchmaking.SetLobbyData(room,"host",Me);
            Refresh();
            ready();
        }

        void Entered(LobbyEnter_t result,bool failed)
        {
            if (closed)
            {
                if(!failed && result.m_EChatRoomEnterResponse==1)SteamMatchmaking.LeaveLobby(new CSteamID(result.m_ulSteamIDLobby));
                return;
            }
            if (failed || result.m_EChatRoomEnterResponse!=1) {failure("This farm is full or unavailable.",true);return;}
            room=new CSteamID(result.m_ulSteamIDLobby);
            Owner=SteamMatchmaking.GetLobbyOwner(room).ToString();
            string version=SteamMatchmaking.GetLobbyData(room,tag);
            if (Owner==Me || version=="" || SteamMatchmaking.GetLobbyData(room,"host")!=Owner)
            {failure("This isn't a Llama Multiplayer farm anymore. Ask the host to open it again.",false);return;}
            if (version!=Wire.Version) {failure(Wire.Mismatch(version),false);return;}
            Refresh();
            ready();
        }

        string described;

        // Friends see this before they join.
        internal void Describe(string farm,string day)
        {
            string now=farm+" | "+day;
            if(closed || now==described || !room.IsValid())return;
            described=now;
            SteamMatchmaking.SetLobbyData(room,about,now);
        }

        internal static string About(CSteamID lobby)
        {
            string farm=SteamMatchmaking.GetLobbyData(lobby,about);
            return farm==""?null:farm+" | "+SteamMatchmaking.GetNumLobbyMembers(lobby)+"/8";
        }

        internal string Joining => room.IsValid()?About(room):null;

        void Refresh()
        {
            members.Clear();
            int count=SteamMatchmaking.GetNumLobbyMembers(room);
            for(int i=0;i<count;i++) members.Add(SteamMatchmaking.GetLobbyMemberByIndex(room,i).ToString());
            foreach(string who in knocking)
            {
                if(!Allowed(who))continue;
                var id=new SteamNetworkingIdentity();
                id.SetSteamID64(ulong.Parse(who));
                SteamNetworkingMessages.AcceptSessionWithUser(ref id);
            }
            knocking.RemoveWhere(members.Contains);
        }

        void Changed(LobbyChatUpdate_t ev)
        {
            if (ev.m_ulSteamIDLobby!=room.m_SteamID || closed) return;
            Refresh();
            string who=ev.m_ulSteamIDUserChanged.ToString();
            if (!members.Contains(who))
            {
                Close(who);
                if (who==Me) failure("Lost connection to the host.",true);
                else if (who==Owner) failure("The host closed the session.",false);
                else left(who);
            }
        }

        bool Allowed(string peer) => !closed && peer!=Me && members.Contains(peer) && (Me==Owner || peer==Owner);
        void Request(SteamNetworkingMessagesSessionRequest_t ev)
        {
            string who=ev.m_identityRemote.GetSteamID64().ToString();
            if (Allowed(who)) SteamNetworkingMessages.AcceptSessionWithUser(ref ev.m_identityRemote);
            else if (!closed) knocking.Add(who);
        }

        public void Send(string to,byte[] bytes,bool reliable)
        {
            if (!Allowed(to)) return;
            var id=new SteamNetworkingIdentity();
            id.SetSteamID64(ulong.Parse(to));
            var pinned=GCHandle.Alloc(bytes,GCHandleType.Pinned);
            try
            {
                int flags=reliable ? Constants.k_nSteamNetworkingSend_Reliable : Constants.k_nSteamNetworkingSend_UnreliableNoDelay;
                var result=SteamNetworkingMessages.SendMessageToUser(ref id,pinned.AddrOfPinnedObject(),(uint)bytes.Length,flags,channel);
                if (reliable && result!=EResult.k_EResultOK) throw new InvalidOperationException("Steam send failed: "+result);
            }
            finally {pinned.Free();}
        }

        public void Poll(Action<string,byte[]> receive)
        {
            int count=SteamNetworkingMessages.ReceiveMessagesOnChannel(channel,incoming,incoming.Length);
            try
            {
                for(int i=0;i<count && !closed;i++)
                {
                    var msg=Marshal.PtrToStructure<SteamNetworkingMessage_t>(incoming[i]);
                    string who=msg.m_identityPeer.GetSteamID64().ToString();
                    if (!Allowed(who) || msg.m_cbSize < 1 || msg.m_cbSize > Wire.maxPacketBytes) continue;
                    byte[] bytes=new byte[msg.m_cbSize];
                    Marshal.Copy(msg.m_pData,bytes,0,bytes.Length);
                    receive(who,bytes);
                }
            }
            finally {for(int i=0;i<count;i++) SteamNetworkingMessage_t.Release(incoming[i]);}
        }
        public void Close(string peer)
        {
            var id=new SteamNetworkingIdentity();
            id.SetSteamID64(ulong.Parse(peer));
            SteamNetworkingMessages.CloseSessionWithUser(ref id);
        }
        public void Dispose()
        {
            if (closed) return;
            closed=true;
            request.Dispose();
            changes.Dispose();
            // Steam may still be answering. We have to leave that lobby once we're in it.
            if(!created.IsActive())created.Dispose();
            if(!entered.IsActive())entered.Dispose();
            foreach(var peer in members) if (peer!=Me) Close(peer);
            if (room.IsValid()) SteamMatchmaking.LeaveLobby(room);
        }
    }
}
