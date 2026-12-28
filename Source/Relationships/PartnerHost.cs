using System;
using System.Collections.Generic;

namespace LlamaCoop
{
    internal sealed class PartnerHost
    {
        const string needRoom="Upgrade the house to add a nursery before moving in together.";
        readonly Session session;
        readonly List<(PlayerInvite invite,float until)> pending=new List<(PlayerInvite,float)>();
        PlayerWedding wedding;

        internal PartnerHost(Session session){this.session=session;}

        void Tell(string who,Parcel m)
        {
            if(session.people.ContainsKey(who))session.Tell(who,m);
        }

        void Explain(string who,string text) => Tell(who,new Parcel{op="plans",data=text});

        int Pending(string who) => pending.FindIndex(p=>p.invite.Includes(who));

        void Finish(int index,string reason)
        {
            var ask=pending[index].invite;
            pending.RemoveAt(index);
            var end=new Parcel{op="plans",instance=ask.id,data=reason};
            Tell(ask.from,end);
            Tell(ask.to,end);
        }

        internal void Leave(string who)
        {
            int index=Pending(who);
            if(index>=0)Finish(index,"The invitation was cancelled.");
            if(wedding!=null && wedding.party.IsPartner(who))EndWedding();
        }

        internal void Tick(float now)
        {
            for(int i=pending.Count-1;i>=0;i--)
                if(now>=pending[i].until)Finish(i,"The invitation expired.");
            if(wedding!=null)Advance(wedding.Tick(now));
        }

        bool CanMeet(string a,string b)
        {
            if(!session.people.TryGetValue(a,out var first) || !session.people.TryGetValue(b,out var second))return false;
            return !session.Busy && !first.watching && !second.watching &&
                first.area!=null && first.area==second.area && first.area!="Mini" &&
                !first.area.StartsWith("Forest#") && first.Near(second.x,second.y,4f);
        }

        bool AtAltar(string who) => wedding!=null && wedding.party.IsPartner(who);

        internal void Receive(string who,Parcel m)
        {
            if(m.instance==null){Ask(who,m.key,m.item);return;}
            if(wedding!=null && wedding.party.id==m.instance)
            {
                Advance(wedding.Reply(who,m.item,session.Unpaused));
                return;
            }
            int index=Pending(who);
            if(index<0 || pending[index].invite.id!=m.instance)return;
            Reply(index,who,m.item);
        }

        void Reply(int index,string who,string reply)
        {
            var (ask,until)=pending[index];
            if(reply=="cancel"){Finish(index,"The invitation was cancelled.");return;}
            if(who!=ask.to)return;
            if(reply=="no"){Finish(index,"Invitation declined.");return;}
            if(reply!="yes")return;
            if(session.Unpaused>=until || !CanMeet(ask.from,who) || !session.farm.CanAsk(ask.from,who,ask.action))
            {
                Finish(index,"Couldn't accept. Check your relationship and stand together.");
                return;
            }
            if(ask.action=="ceremony" && wedding!=null)
            {
                Finish(index,"Wait for the other wedding to finish.");
                return;
            }
            if(ask.action=="share" && !session.RoomForKids(ask.from,who)){Finish(index,needRoom);return;}
            Finish(index,null);
            if(ask.action=="ceremony")
                wedding=new PlayerWedding(session.InvitePlayers(ask.from,who),session.Unpaused);
            else Change(ask.from,who,ask.action);
        }

        void Ask(string who,string other,string action)
        {
            if(!session.farm.CanAsk(who,other,action)){Explain(who,"That relationship has changed or someone is already taken.");return;}
            if(AtAltar(who)){Explain(who,"Finish your wedding first.");return;}
            if(action=="break up" || action=="cancel engagement" || action=="divorce" || action=="separate")
            {
                int index=Pending(who);
                if(index>=0 && pending[index].invite.Includes(other))Finish(index,"The invitation was cancelled.");
                Change(who,other,action);
                return;
            }
            if(!CanMeet(who,other) || AtAltar(other)){Explain(who,"Stand near each other first.");return;}
            if(Pending(who)>=0 || Pending(other)>=0){Explain(who,"There's already an invitation waiting.");return;}
            if(action=="share" && !session.RoomForKids(who,other)){Explain(who,needRoom);return;}
            if(action=="baby" && session.Nursery(who,other) is string reason){Explain(who,reason);return;}
            var ask=new PlayerInvite(who,other,action,Guid.NewGuid().ToString("N"));
            pending.Add((ask,session.Unpaused+60));
            var offer=new Parcel{op="plans",key=other,name=who,item=action,instance=ask.id};
            Tell(who,offer);
            Tell(other,offer);
            Explain(who,"Waiting for "+session.people[other].name+" to answer.");
        }

        void MovedOut(string who,string partner,string home,string action)
        {
            var farm=session.farm;
            string note=action=="divorce"?"You divorced "+farm.players[partner].name+".":"You live separately now.";
            if(home==partner)
                note+="\n"+(farm.players[who].home>0?"Your mail will go to your own house again.":
                    "Check your mail at the farmhouse.");
            Explain(who,note);
        }

        void Change(string a,string b,string action)
        {
            if(action=="baby")
            {
                string note=session.ExpectChild(a,b);
                Explain(a,note);
                Explain(b,note);
                return;
            }
            var farm=session.farm;
            string home=farm.couples.Find(c=>c.Other(a)==b)?.home;
            if(!session.CommitRelationship(a,b,action))return;
            if(action=="share")
            {
                string note="You live together now. Check your mail at "+farm.players[a].name+"'s house.";
                Explain(a,note);
                Explain(b,note);
                return;
            }
            if(action=="separate" || action=="divorce")
            {
                MovedOut(a,b,home,action);
                MovedOut(b,a,home,action);
                return;
            }
            string text=action=="date"?"You're dating ":action=="propose"?"You're engaged to ":
                action=="cancel engagement"?"Engagement called off. Still dating ":"You broke up with ";
            Explain(a,text+session.farm.players[b].name+".");
            Explain(b,text+session.farm.players[a].name+".");
        }

        void Advance(Vows stage)
        {
            var w=wedding.party;
            if(stage==w.stage)return;
            if(stage==Vows.End || stage==Vows.Married && !session.CommitRelationship(w.owner,w.partner,"ceremony"))
            {
                EndWedding();
                return;
            }
            session.Announce(new Parcel{op="wedding",item="vows",instance=w.id,key=w.owner,
                pose=(int)stage,data=wedding.Line(stage)});
        }

        void EndWedding()
        {
            var party=wedding.party;
            wedding=null;
            session.Announce(new Parcel{op="wedding",item="end",key=party.owner,instance=party.id});
            if(party.stage==Vows.Married)return;
            const string text="Wedding postponed. You're still engaged.";
            Explain(party.owner,text);
            Explain(party.partner,text);
        }
    }
}
