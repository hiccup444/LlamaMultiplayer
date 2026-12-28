using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class Ceremony
    {
        internal const float speakTime=6f, walkAt=3.7f, pauseAt=walkAt+2.85f, walkoutTime=pauseAt+1.5f;
        internal string id,owner,couple;
        internal int spouse,speaker;
        internal int[] family;
        internal readonly List<string> seats=new List<string>();
        internal string line;
        internal readonly HashSet<string> dates=new HashSet<string>();
        internal bool asked,waiting;
        internal float until,jumped;
        internal string interrupter,walkedOut;
        internal bool declined,ended;
        internal string partner;
        internal Vows stage;
        internal bool IsPartner(string id) => partner!=null && (owner==id || partner==id);
    }

    internal sealed partial class Session
    {
        readonly Dictionary<string,Ceremony> weddings=new Dictionary<string,Ceremony>();
        Ceremony mine,visit,toAltar;

        internal void Announce(Parcel m)
        {
            WeddingUpdate(m);
            Broadcast(m);
        }

        internal Ceremony InvitePlayers(string a,string b)
        {
            var friends=new List<int>();
            foreach(var slot in native.npc)
                if(farm.players[a].Friend(slot) || farm.players[b].Friend(slot))
                    friends.Add(((CharacterInfo)native.game.objects[slot]).id);
            Announce(new Parcel{op="wedding",item="players",instance=System.Guid.NewGuid().ToString("N"),
                key=a,name=b,data=people[a].name+" and "+people[b].name,nearby=friends.ToArray()});
            return weddings[a];
        }

        void GoToAltar()
        {
            var w=toAltar;
            toAltar=null;
            if(w.ended)return;
            plugin.ui.Hide();
            if(!FreeToAttend || visit!=null)
            {
                Partner("later",id:w.id);
                return;
            }
            Appearance();
            visit=w;
            scene.GoToMiniGame(MiniGame.Wedding);
        }

        internal bool Attending => visit!=null;
        internal Ceremony Invitation => weddings.Count==0?null:weddings.Values.FirstOrDefault(w=>w.owner!=Me && !w.declined);

        void WeddingMessage(Ceremony wedding,string what,int speaker=0,string line=null)
        {
            var m=new Parcel{op="wedding",instance=wedding.id,key=wedding.owner,item=what,
                count=wedding.spouse,pose=speaker,data=line};
            if(what=="invite")m.nearby=wedding.family;
            AskHost(m);
        }

        [FromGuest("wedding")]
        void RelayWedding(string who,Parcel m)
        {
            m.token=null;
            m.name=who;
            if(m.item=="attend")m.count=0;
            if(m.key==null || m.instance==null)return;
            if(m.item=="invite")
            {
                if(who!=m.key || weddings.ContainsKey(who) || m.nearby==null)return;
            }
            else if(!weddings.TryGetValue(m.key,out var party) || party.id!=m.instance ||
                who!=m.key && m.item!="attend" && m.item!="leave" && m.item!="wait" && m.item!="quiet")return;
            if(m.item=="wait" || m.item=="quiet")
            {
                var open=weddings[m.key];
                if(!open.waiting || Unpaused>=open.until || !open.dates.Contains(who))return;
            }
            WeddingUpdate(m);
            Broadcast(m);
        }

        [FromHost("wedding")]
        void WeddingUpdate(Parcel m)
        {
            if(m.item=="players")
            {
                var couple=new Ceremony{id=m.instance,owner=m.key,partner=m.name,spouse=-1,
                    couple=m.data,family=m.nearby};
                weddings[m.key]=couple;
                if(couple.IsPartner(Me))
                {
                    couple.declined=true;
                    toAltar=couple;
                }
                return;
            }
            if(m.item=="invite")
            {
                if(!people.TryGetValue(m.key,out var person))return;
                var partner=native.npc.Select(i=>(CharacterInfo)native.game.objects[i]).FirstOrDefault(c=>c.id==m.count);
                if(!partner)return;
                var party=new Ceremony{id=m.instance,owner=m.key,spouse=m.count,family=m.nearby,
                    couple=person.name+" and "+partner.m.name};
                weddings[m.key]=party;
                if(m.key==Me)mine=party;
                return;
            }
            if(!weddings.TryGetValue(m.key,out var w) || w.id!=m.instance)return;
            switch(m.item)
            {
                case "vows":
                    w.stage=(Vows)m.pose;
                    w.line=m.data;
                    w.waiting=w.stage==Vows.Interruption;
                    if(w.waiting)w.until=Unpaused+Ceremony.speakTime;
                    if(w.stage>Vows.Interruption)WentOn(w);
                    break;
                case "line": w.speaker=m.pose;w.line=m.data;break;
                case "pause":
                    w.waiting=true;
                    w.until=Unpaused+Ceremony.speakTime;
                    break;
                case "wait":
                    w.waiting=false;
                    w.interrupter=m.name;
                    w.jumped=Unpaused;
                    break;
                case "quiet": w.dates.Remove(m.name);break;
                case "resume":
                    w.waiting=false;
                    WentOn(w);
                    break;
                case "attend":
                    if(!w.seats.Contains(m.name))
                    {
                        if(m.count==1)w.walkedOut=m.name;
                        else if(w.walkedOut==m.name)w.walkedOut=null; // they came back
                        if(m.pose==1 && !w.waiting && w.stage<=Vows.Welcome)w.dates.Add(m.name);
                        int seat=w.seats.IndexOf(null);
                        if(seat<0)w.seats.Add(m.name);
                        else w.seats[seat]=m.name;
                        if(w==mine || w==visit)seatingChanged=true;
                        if(w==mine && people.TryGetValue(m.name,out var guest))plugin.Note(guest.name+" joined the wedding.");
                    }
                    break;
                case "leave":
                    w.dates.Remove(m.name);
                    int index=w.seats.IndexOf(m.name);
                    if(index>=0){w.seats[index]=null;if(w==mine || w==visit)seatingChanged=true;}
                    break;
                case "end":
                    w.ended=true;
                    weddings.Remove(w.owner);
                    if(w==mine)mine=null;
                    break;
            }
        }

        // We may not have seen them walk out, but anyone who joins now should know.
        void WentOn(Ceremony w)
        {
            if(w==mine || w==visit || w.interrupter==null)return;
            w.walkedOut=w.interrupter;
            w.interrupter=null;
        }

        // Someone who joins in the middle can still watch.
        void ShowWeddings(string who)
        {
            foreach(var w in weddings.Values)
            {
                Send(who,new Parcel{op="wedding",item=w.partner==null?"invite":"players",instance=w.id,key=w.owner,
                    name=w.partner,data=w.couple,count=w.spouse,nearby=w.family});
                foreach(string key in w.seats)
                    if(key!=null)Send(who,new Parcel{op="wedding",item="attend",instance=w.id,key=w.owner,name=key,count=key==w.walkedOut?1:0});
                if(w.partner!=null)Send(who,new Parcel{op="wedding",item="vows",instance=w.id,key=w.owner,pose=(int)w.stage,data=w.line});
                else if(w.line!=null)Send(who,new Parcel{op="wedding",item="line",instance=w.id,key=w.owner,pose=w.speaker,data=w.line});
            }
        }

        void WeddingDeparture(string who)
        {
            foreach(var w in weddings.Values.ToArray())
            {
                if(w.owner==who)RelayWedding(who,new Parcel{op="wedding",item="end",key=w.owner,instance=w.id});
                else if(w.seats.Contains(who))
                    RelayWedding(who,new Parcel{op="wedding",item="leave",key=w.owner,instance=w.id});
            }
        }

        internal bool FreeToAttend => hero && hero.canMove && scene && !paused && !PersonalScene &&
            !Attending && !SceneTransition.transitionInProgress && !hero.blockAllActions && !hero.pickMenu &&
            !pending && talkingId<0 && GameMenu && !GameMenu.open &&
            area!=null && !area.StartsWith("Forest#") && !SceneController.ActiveSceneIsMiniGame();

        internal void Attend(Ceremony w)
        {
            plugin.ui.Hide();
            if(w.ended || !FreeToAttend || toAltar!=null){plugin.Note("Can't leave right now.");return;}
            Appearance();
            visit=w;
            w.declined=true;
            scene.GoToMiniGame(MiniGame.Wedding);
        }
    }
}
