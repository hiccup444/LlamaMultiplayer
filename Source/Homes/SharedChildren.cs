using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Farmer
    {
        public string namingParent,otherParent;
        public int nursery,dueDay,nurseryVersion;
        public Dictionary<int,Parent> sharedKids;

        internal Player.Appearance Look()=>JsonUtility.FromJson<Player.Appearance>(
            Native.Compact(JObject.Parse(personal[Native.player])["appearance"]));
    }

    internal sealed partial class Session
    {
        string namingParent;

        internal bool RoomForKids(string owner,string partner)
        {
            if(Homes.Level(farm.players[owner].home)>=2)return true;
            // The game adds the child's id as soon as either parent is expecting.
            foreach(string id in new[]{owner,partner})
            {
                var f=farm.players[id];
                if(f.namingParent!=null || JObject.Parse(f.personal[Native.player])["childrenCharId"]?.HasValues==true)return false;
            }
            return true;
        }

        internal string Nursery(string a,string b)
        {
            var address=farm.couples.Find(c=>c.Other(a)==b)?.home;
            if(address==null)return "Move in together first.";
            int slot=farm.players[address].home;
            if(people[a].area!=Homes.Room(slot) || people[b].area!=Homes.Room(slot))
                return "Stand together inside your shared house.";
            if(Homes.Level(slot)<2)return "Upgrade your shared house to add a nursery first.";
            foreach(string id in new[]{a,b})
            {
                var parent=farm.players[id];
                int children=0;
                foreach(int i in native.personal)
                {
                    if(!(native.game.objects[i] is ChildrenInfo))continue;
                    var kid=JsonUtility.FromJson<CharacterInfo.Mutable>(parent.personal[i]);
                    if(kid.status==CharacterInfo.LifeStatus.Unborn || parent.namingParent!=null)
                        return "You're already expecting a child.";
                    if(kid.status==CharacterInfo.LifeStatus.Born)children++;
                }
                if(children>=ChildrenManager.MaxNumChildren)return "One of you already has four children.";
            }
            return null;
        }

        internal string ExpectChild(string a,string b)
        {
            string reason=Nursery(a,b);
            if(reason!=null)return reason;
            var couple=farm.couples.Find(c=>c.Other(a)==b);
            string owner=couple.home,partner=couple.Other(owner);
            var first=farm.players[owner];
            var second=farm.players[partner];
            var manager=SceneLookup.One<ChildrenManager>();
            const string later="Couldn't prepare the nursery. Try again in a moment.";
            if(!manager)return later;

            // They might already have children from earlier marriages.
            int FreeSlot(Farmer f)=>FamilyParents.List(manager).FindIndex(k=>
                JsonUtility.FromJson<CharacterInfo.Mutable>(f.personal[native.game.objects.IndexOf(k)]).status==CharacterInfo.LifeStatus.NotAlive);

            int one=FreeSlot(first),two=FreeSlot(second);
            if(one<0 || two<0)return later;
            string baby=FamilyParents.Create(manager,first.Look(),second.Look(),one,Today);
            if(baby==null)return later;
            string key=System.Guid.NewGuid().ToString("N");
            Reserve(owner,partner,one);
            Reserve(partner,owner,two);
            Save();
            return "Your child arrives in 10 days. "+first.name+" will pick the name.";

            void Reserve(string id,string other,int slot)
            {
                var child=FamilyParents.List(manager)[slot];
                var f=farm.players[id];
                var player=JObject.Parse(f.personal[Native.player]);
                var ids=(JArray)(player["childrenCharId"]??=new JArray());
                if(!ids.Values<int>().Contains(child.id))ids.Add(child.id);
                f.personal[Native.player]=Native.Compact(player);
                f.namingParent=owner;
                f.otherParent=other;
                f.nursery=native.game.objects.IndexOf(child);
                f.personal[f.nursery]=baby;
                f.sharedKids??=new Dictionary<int,Parent>();
                f.sharedKids[f.nursery]=new Parent{child=key,id=other,name=farm.players[other].name,birthHome=first.home};
                f.dueDay=Today+10;
                Tell(id,new Parcel{op="child",count=f.nursery,data=baby,key=owner,parents=f.sharedKids,nurseryVersion=++f.nurseryVersion});
            }
        }

        internal void ShareName(string who,Farmer f)
        {
            if(f.namingParent!=who || f.otherParent==null || !farm.players.TryGetValue(f.otherParent,out var other) ||
                other.namingParent!=who || other.otherParent!=who)return;
            var row=f.personal[f.nursery];
            var child=JsonUtility.FromJson<CharacterInfo.Mutable>(row);
            if(child.status!=CharacterInfo.LifeStatus.Born || string.IsNullOrWhiteSpace(child.name))return;

            string partner=f.otherParent;
            other.personal[other.nursery]=row;
            // The other parent can be offline when the name is picked.
            var mail=new JObject();
            for(int i=65;i<=67;i++)mail[i.ToString()]=new JArray(Today,0,-1,0);
            other.personal[Native.mailbox]=Letters.Merge(Native.mailbox,other.personal[Native.mailbox],Native.Compact(mail));
            f.namingParent=other.namingParent=f.otherParent=other.otherParent=null;
            other.nurseryVersion++;
            if(people.ContainsKey(partner))Tell(partner,new Parcel{op="child",count=other.nursery,data=row,nurseryVersion=other.nurseryVersion});
        }

        [FromHost("child",true)]
        void Child(Parcel m)
        {
            var kid=(ChildrenInfo)native.game.objects[m.count];
            kid.m=JsonUtility.FromJson<CharacterInfo.Mutable>(Native.Portable(m.data));
            var ids=native.Person.childrenCharId;
            if(!ids.Contains(kid.id))ids.Add(kid.id);
            if(m.parents!=null)parents=m.parents;
            nurseryVersion=m.nurseryVersion;
            namingParent=m.key;
            Touch(Native.player);
            Touch(m.count);
            // The host rolled the personality on a copy. Set up this farmer's dialogue and schedule too.
            refreshKids=true;
            if(kid.m.status==CharacterInfo.LifeStatus.Born)
            {
                var box=(Mailbox)native.game.objects[Native.mailbox];
                for(int i=65;i<=67;i++)box.Redeliver(i,Today);
                Touch(Native.mailbox);
            }
            FamilyMorning();
        }
    }
}
