using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const int mostPlayers=8;
        readonly SentHerds sentHerds=new SentHerds();
        readonly HashSet<string> joining=new HashSet<string>();

        internal void Roster()
        {
            if(!Hosting) return;
            steps.Share(flush: true); // the roster includes the last step
            if(link is SteamLink lobby)lobby.Describe(farm.title,native.Clock.daysToDateSeasonYear(Today));
            nurseryDay=-1;
            PartyChanged();
            var previous=new HashSet<int>(married);
            taken.Clear();married.Clear();
            foreach(var f in farm.players.Values)
            {
                if(f.spouse>=0) {taken.Add(f.spouse);married.Add(f.spouse);}
                if(f.fiance>=0) taken.Add(f.fiance);
            }
            schedules|=!previous.SetEquals(married);
            foreach(var pair in people)pair.Value.promised=farm.Taken(pair.Key);
            ShowRomances(farm.Romances());
            Addresses();
            FamilyChanged();
            Broadcast(new Parcel{op="people",homes=homes,rows=romances,people=people,couples=farm.couples,key=Wire.Json(married),data=Wire.Json(taken),count=paused?1:0});
        }
        void Admit(string who,string profile,Parcel hello=null)
        {
            void Refuse(string why) => Send(who,new Parcel{op="bye",name=why});
            if(leavingFarm){Refuse("The host is closing the farm.");return;}
            if(people.Count>=mostPlayers){Refuse("This farm is full.");return;}
            if(people.ContainsKey(who)){Send(who,new Parcel{op="bye",name="You're already on this farm. Try again in a moment.",pose=1});return;}
            if(!running || ChangingDay)
            {
                if(profile!=null && (!joining.Contains(who) || profile.Length>12000))return;
                arrivals[who]=(profile,hello);
                Send(who,new Parcel{op="overnight"});
                return;
            }
            if(!farm.players.TryGetValue(who,out var player))
            {
                if(profile==null)
                {
                    joining.Add(who);
                    Send(who,new Parcel{op="create"});
                    return;
                }
                if(!joining.Remove(who) || profile.Length>12000 || !native.ValidLook(JObject.Parse(profile)["appearance"]?.ToString()))
                {Refuse("The host couldn't read your farmer. Join again.");return;}
                player=native.NewPlayer(profile,native.Clock.days);
                if(string.IsNullOrWhiteSpace(player.name) || player.name.Length>48){Refuse("Pick a different name for your farmer.");return;}
                farm.players.Add(who,player);
            }
            else FinishWalks(who); // The host may have quit mid-walk.
            native.LocateAnimals();
            Scan(true);
            var member=new Member{name=player.name,heard=Now,token=Guid.NewGuid().ToString("N"),number=NextNumber()};
            people.Add(who,member);
            farmClock.Capture();
            bool newDay=player.lastVisit>=0 && player.lastVisit!=native.Clock.days;
            if(!newDay)player.lastVisit=native.Clock.days;
            greeted.TryGetValue(who,out var attempt);
            var welcome=new Parcel{op="welcome",instance=attempt,item=farm.id,homes=homes,kids=visitingKids.list,pose=newDay?1:0,seed=worldSeed,run=player.soloRun,count=groupRun,epoch=MazeFlags,seq=bestFloor,name=farm.title,adoptions=farm.adoptions,rows=farm.View(who),previous=farm.revisions,
                token=member.token,loot=farm.drops,people=people,family=player.family,namingParent=player.namingParent,
                parents=player.sharedKids,nurseryVersion=player.nurseryVersion,wardrobe=wardrobe};
            sentHerds.Prepare(who,welcome,hello);
            Send(who,welcome);
            Roster();
            SendMaze();
            ShowWeddings(who);
            MissedBell(who);
            switches.CatchUp(who);
            News(player.name+" joined.",who);
        }

        int lastNumber=new Random().Next(ushort.MaxValue);

        // Movement uses these in place of Steam IDs. Everyone who joins gets a new one, so nobody's late packets can move someone else.
        int NextNumber() => lastNumber=lastNumber%ushort.MaxValue+1;

        internal string Numbered(int number)
        {
            foreach(var pair in people)if(pair.Value.number==number)return pair.Key;
            return null;
        }

        internal void Kick(string peer)
        {
            Drop(peer,"The host kicked you. You can still rejoin.");
        }

        internal void Ban(string peer)
        {
            if(!Hosting || peer==Me) return;
            farm.banned.Add(peer);
            Drop(peer,banNotice);
        }

        internal void Unban(string peer)
        {
            if(!Hosting || !farm.banned.Remove(peer)) return;
            Store();
        }

        const string banNotice="You're banned from this farm.";
        void Drop(string peer,string reason)
        {
            if(!Hosting || peer==Me) return;
            Send(peer,new Parcel{op="bye",name=reason,pose=reason==disconnectNotice?1:0});
            Gone(peer,reason==disconnectNotice?" lost the connection.":reason==banNotice?" was banned.":" was kicked.");
        }
        void News(string text,string except=null)
        {
            var m=new Parcel{op="tell",data=text};
            Broadcast(m,except);
            HearNews(m);
        }

        [FromHost("tell")]
        void HearNews(Parcel m)
        {
            if(running && !Watching)plugin.Note(m.data);
        }

        internal void Gone(string who) => Gone(who," lost the connection.");
        void Gone(string who,string how)
        {
            arrivals.Remove(who);
            joining.Remove(who);
            greeted.Remove(who);
            if(!Hosting || !people.TryGetValue(who,out var member)) return;
            SendAnimalsHome(who);
            FinishWalks(who);
            people.Remove(who);
            whereabouts.Forget(who);
            LeftSummary(who);
            partners.Leave(who);
            ForgetTaming(who);
            WeddingDeparture(who);
            viewers.Remove(who);
            VisitMaze(who,member.area,null);
            LeaveRoom(member.area,who);
            Roster();
            farmClock.Capture();
            News(member.name+how);
            farm.delays=routes.Snapshot();
            Store();
            CheckMorning();
        }

        [FromGuest("leave")]
        void Leaving(string who,Parcel m)
        {
            Gone(who," left.");
            Send(who,new Parcel{op="left",token=m.token});
        }

        [FromGuest("look")]
        void Look(string who,Parcel m)
        {
            if(!native.ValidLook(m.data))return;
            people[who].look=m.data;
            people[who].female=m.count==1;
            Roster();
        }

        [FromHost("people")]
        void ReadRoster(Parcel m)
        {
            if(homes!=null && m.homes!=null)
                for(int i=0;i<homes.Length;i++)
                    if(homes[i]?.owner!=m.homes[i]?.owner || homes[i]?.partner!=m.homes[i]?.partner)schedules=true;
            homes=m.homes;
            otherCouples=m.couples;
            foreach(var pair in people)
            {
                if(m.people.TryGetValue(pair.Key,out var incoming))incoming.KeepPosition(pair.Value);
                if(incoming==null)whereabouts.Forget(pair.Key);
                if(incoming==null || incoming.area!=pair.Value.area)viewers.Remove(pair.Key);
            }
            if(!people.Values.Any(p=>p.ready))
            {
                var first=m.people.FirstOrDefault(p=>p.Value.ready);
                if(first.Key!=null)WentToBed(first.Key,first.Value);
            }
            people=m.people;
            PartyChanged();
            UpdateLeaders();
            var spouses=Wire.Read<int[]>(m.key);
            schedules|=!married.SetEquals(spouses);
            married.Clear();married.UnionWith(spouses);
            taken.Clear();taken.AddRange(Wire.Read<int[]>(m.data));
            ShowRomances(m.rows);
            Pause(m.count==1);
        }
    }
}
