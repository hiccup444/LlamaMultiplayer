using System;
using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    // Two firstborns both have id 100. Only use that id on their parents' saves.
    internal sealed class Youngster
    {
        public int number,slot,otherSlot,door,age,personality,seat,bed,afterSchool;
        public string parent,other,name,walking;
        public ChildrenInfo.Appearance look;

        internal int Row(string who)=>parent==who?slot:other==who?otherSlot:-1;
    }

    internal sealed partial class Session
    {
        bool checkKids=true;
        string lastKids;
        // Keep numbers stable when a new sibling changes the order of the class.
        readonly Dictionary<(string,int),int> childNumbers=new Dictionary<(string,int),int>();
        internal readonly FamilyVisitors visitingKids=new FamilyVisitors();

        internal void FamilyChanged()=>checkKids=true;

        void CheckChildren()
        {
            if(!Hosting || !checkKids || homes==null)return;
            checkKids=false;
            var children=Residents();
            string now=Wire.Json(children);
            if(now==lastKids)return;
            lastKids=now;
            visitingKids.Update(children);
            Broadcast(new Parcel{op="kids",kids=children});
        }

        // Both parents can press Walk before either sees the other leave.
        internal string ChildRow(Farmer f,int row,string json,Parcel answer)
        {
            if(f.sharedKids==null || !f.sharedKids.TryGetValue(row,out var parent) ||
                parent.child==null || parent.id==null || !people.ContainsKey(parent.id))return json;
            var other=farm.players[parent.id];
            if(other.sharedKids==null || !JsonUtility.FromJson<CharacterInfo.Mutable>(json).follow)return json;
            foreach(var pair in other.sharedKids)
            {
                if(pair.Value.child!=parent.child)continue;
                if(!JsonUtility.FromJson<CharacterInfo.Mutable>(other.personal[pair.Key]).follow)break;
                var kid=Newtonsoft.Json.Linq.JObject.Parse(json);
                kid["follow"]=false;
                answer.key="walk";
                answer.previous[row]=farm.Revision(row);
                answer.rows[row]=Native.Compact(kid);
                return answer.rows[row];
            }
            return json;
        }

        void FinishWalks(string who)
        {
            var f=farm.players[who];
            foreach(int row in native.personal)
            {
                if(!(native.game.objects[row] is ChildrenInfo))continue;
                var kid=Newtonsoft.Json.Linq.JObject.Parse(f.personal[row]);
                if((bool?)kid["follow"]!=true)continue;
                kid["follow"]=false;
                f.personal[row]=Native.Compact(kid);
            }
        }

        Youngster[] Residents()
        {
            var kids=new List<Youngster>();
            var shared=new Dictionary<string,Youngster>();
            for(int door=0;door<homes.Length;door++)
            {
                var address=homes[door];
                if(address==null || Array.Exists(homes,h=>h?.partner==address.owner))continue;
                Add(address.owner,door);
                if(address.partner!=null)Add(address.partner,door);
            }
            School.Seats(kids);
            NurseryBeds.Assign(kids);
            return kids.ToArray();

            void Add(string id,int door)
            {
                var f=farm.players[id];
                int missed=Math.Max(0,Today-(f.family?.day??Today));
                foreach(int i in native.personal)
                {
                    if(!(native.game.objects[i] is ChildrenInfo))continue;
                    var kid=JsonUtility.FromJson<CharacterInfo.Mutable>(f.personal[i]);
                    if(kid.status!=CharacterInfo.LifeStatus.Born || kid.appearance==null)continue;
                    var walking=kid.follow && people.ContainsKey(id)?id:null;
                    Parent pair=default;
                    f.sharedKids?.TryGetValue(i,out pair);
                    int room=NurseryDoor(id,door,pair);
                    string key=pair.child;
                    if(key!=null && shared.TryGetValue(key,out var first))
                    {
                        first.walking??=walking;
                        if(Homes.Level(room)>=2 && (pair.birthHome==room || Homes.Level(first.door)<2))first.door=room;
                        continue;
                    }

                    int days=Math.Min(missed,Math.Max(0,Today-kid.birthday));
                    if(!childNumbers.TryGetValue((id,i),out int number))
                        childNumbers[(id,i)]=number=Classmate.first+childNumbers.Count;
                    var child=new Youngster{number=number,slot=i,door=room,parent=id,name=kid.name,age=Math.Min(180,kid.age+days),
                        walking=walking,personality=kid.personality,look=kid.appearance};
                    if(key!=null)
                    {
                        shared.Add(key,child);
                        OtherParent(child,pair);
                    }
                    kids.Add(child);
                }
            }
        }

        void OtherParent(Youngster child,Parent pair)
        {
            if(pair.id==null || !farm.players.TryGetValue(pair.id,out var other) || other.sharedKids==null)return;
            foreach(var row in other.sharedKids)
            {
                if(row.Value.child!=pair.child)continue;
                child.other=pair.id;
                child.otherSlot=row.Key;
                // A parent without their own cottage might never come up in the door list.
                if(people.ContainsKey(pair.id) && other.home==0 && pair.id!=farm.host &&
                    JsonUtility.FromJson<CharacterInfo.Mutable>(other.personal[row.Key]).follow)child.walking??=pair.id;
                break;
            }
        }

        // After a move, use a nursery the child can still get to.
        int NurseryDoor(string who,int door,Parent pair)
        {
            if(Homes.Level(door)>=2)return door;
            if(pair.birthHome is int birth && birth>=0 && birth<=Homes.Count && Homes.Level(birth)>=2)return birth;
            foreach(string id in new[]{who,pair.id})
            {
                if(id==null || !farm.players.TryGetValue(id,out var f))continue;
                if((id==farm.host || f.home>0) && Homes.Level(f.home)>=2)return f.home;
            }
            return door;
        }

        [FromHost("kids",true)]
        void MeetKids(Parcel m)=>visitingKids.Update(m.kids);
    }
}
