using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    internal enum Relationship { None, Dating, Engaged, Married }

    // One entry per couple. Never put a Steam ID in the game's NPC list.
    internal sealed class Couple
    {
        public readonly string a,b,nameA,nameB,home;
        public readonly Relationship status;

        public Couple(string a,string b,string nameA,string nameB,Relationship status,string home=null)
        {
            this.a=a;
            this.b=b;
            this.nameA=nameA;
            this.nameB=nameB;
            this.status=status;
            this.home=home;
        }

        internal string Other(string who) => a==who?b:b==who?a:null;
        internal string Name(string who) => a==who?nameA:nameB;
    }

    internal sealed partial class Farm
    {
        internal bool Committed(string id) => couples.Any(c=>c.Other(id)!=null && c.status>=Relationship.Engaged);

        internal bool Taken(string id) => players[id].fiance>=0 || players[id].spouse>=0 || Committed(id);

        internal bool CanAsk(string a,string b,string action)
        {
            if(a==b || a==null || b==null || !players.ContainsKey(a) || !players.ContainsKey(b))return false;
            var couple=couples.Find(c=>c.Other(a)==b);
            var status=couple?.status ?? Relationship.None;
            switch(action)
            {
                case "date": return status==Relationship.None && !Taken(a) && !Taken(b);
                case "propose": return status==Relationship.Dating && !Taken(a) && !Taken(b);
                case "ceremony": case "cancel engagement": return status==Relationship.Engaged;
                case "break up": return status==Relationship.Dating;
                case "share": return status==Relationship.Married && couple.home!=a && (a==host || players[a].home>0);
                case "baby": case "separate": return status==Relationship.Married && couple.home!=null;
                case "divorce": return status==Relationship.Married;
            }
            return false;
        }

        internal bool ChangeCouple(string a,string b,string action)
        {
            if(!CanAsk(a,b,action))return false;
            Relationship status;
            switch(action)
            {
                case "date": case "cancel engagement": status=Relationship.Dating;break;
                case "propose": status=Relationship.Engaged;break;
                case "ceremony": case "share": case "separate": status=Relationship.Married;break;
                case "break up": case "divorce": status=Relationship.None;break;
                default: return false;
            }
            couples.RemoveAll(c=>c.Other(a)==b);
            if(status!=Relationship.None)couples.Add(new Couple(a,b,players[a].name,players[b].name,status,action=="share"?a:null));
            return true;
        }
    }

    internal sealed class PlayerInvite
    {
        internal readonly string from,to,action,id;
        internal PlayerInvite(string from,string to,string action,string id)
        {
            this.from=from;
            this.to=to;
            this.action=action;
            this.id=id;
        }

        internal bool Includes(string who) => from==who || to==who;
    }

    internal sealed partial class Session
    {
        List<Couple> otherCouples=new List<Couple>();
        internal List<Couple> Couples => Hosting?farm.couples:otherCouples;
        internal bool Promised(string who) => Couples.Any(c=>c.Other(who)!=null && c.status>=Relationship.Engaged);
        internal Couple Together(string who) => Couples.Find(c=>c.Other(Me)==who);
        internal bool Nearby(string who)
        {
            if(!people.TryGetValue(who,out var other) || !hero || other.watching || other.area!=area)return false;
            var pos=hero.transform.position;
            return other.Near(pos.x,pos.y,3.5f);
        }

        internal PlayerInvite plan;
        internal bool Incoming => plan!=null && plan.to==Me;

        internal void Partner(string action,string other=null,string id=null)
        {
            AskHost(new Parcel{op="partner",item=action,key=other,instance=id});
        }

        [FromGuest("partner")]
        void AskPartner(string who,Parcel m) => partners.Receive(who,m);

        internal bool CommitRelationship(string a,string b,string action)
        {
            if(!farm.ChangeCouple(a,b,action))return false;
            RerouteFamily();
            Roster();
            Save();
            return true;
        }

        [FromHost("plans")]
        internal void Plans(Parcel m)
        {
            if(m.item=="date" || m.item=="propose" || m.item=="ceremony" || m.item=="share" || m.item=="baby")
                plan=new PlayerInvite(m.name,m.key,m.item,m.instance);
            else if(plan!=null && m.instance==plan.id)plan=null;
            if(m.data!=null)plugin.Note(m.data);
        }
    }
}
