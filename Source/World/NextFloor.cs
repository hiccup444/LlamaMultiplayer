using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    // Using the statue gives the others a few seconds to say they aren't done.
    internal sealed partial class Session
    {
        sealed class Descent
        {
            internal string who;
            internal float at;
            internal readonly HashSet<string> agreed=new HashSet<string>(),warned=new HashSet<string>();
        }

        const float warning=6; // seconds
        readonly Dictionary<string,Descent> descents=new Dictionary<string,Descent>();
        string descendingFrom;
        float descendAt;
        internal bool Descending => descendingFrom!=null && descendingFrom==area && Now<descendAt+2;
        internal int DescendIn => UnityEngine.Mathf.Max(0,UnityEngine.Mathf.CeilToInt(descendAt-Now));

        void AskToDescend(string who,string floor)
        {
            if(!descents.TryGetValue(floor,out var plan))descents[floor]=plan=new Descent{who=who};
            plan.agreed.Add(who);
            TickDescents();
        }

        void TellFloor(Parcel m)
        {
            Broadcast(m,onlyArea:m.area);
            if(area==m.area)ReadDescent(m);
        }

        void TickDescents()
        {
            foreach(var pair in descents.ToArray())
            {
                string floor=pair.Key;
                var plan=pair.Value;
                bool anyone=false,everyone=true,arrived=false;
                foreach(var person in people)
                {
                    if(person.Value.area!=floor)continue;
                    if(plan.agreed.Contains(person.Key))anyone=true;
                    else everyone=false;
                    arrived|=plan.warned.Add(person.Key);
                }
                if(!anyone || paused)
                {
                    descents.Remove(floor);
                    TellFloor(new Parcel{op="descend",area=floor});
                }
                else if(everyone || !arrived && Now>=plan.at)
                {
                    descents.Remove(floor);
                    Descend(floor);
                }
                else if(arrived)
                {
                    // Someone who just got here gets the same warning.
                    plan.at=Now+warning;
                    TellFloor(new Parcel{op="descend",area=floor,key=plan.who,name=people.TryGetValue(plan.who,out var starter)?starter.name:"The group",time=warning});
                }
            }
        }

        void Gathering(string who)
        {
            var m=new Parcel{op="gathering",key=who,name=people[who].name};
            Broadcast(m,who);
            if(who!=Me)Gather(m);
        }

        [FromHost("gathering")]
        void Gather(Parcel m)
        {
            if(!Watching)plugin.Note(m.name+" started a group in the Maze Forest. Walk in to join.");
        }

        internal void HoldOn() => AskHost(new Parcel{op="holdOn",area=area});

        [FromGuest("holdOn")]
        void AskedToWait(string who,Parcel m)
        {
            if(m.area==null || people[who].area!=m.area || !descents.Remove(m.area))return;
            TellFloor(new Parcel{op="descend",area=m.area,name=people[who].name});
        }

        [FromHost("descend")]
        void ReadDescent(Parcel m)
        {
            if(m.area!=area)return;
            descendingFrom=m.key==null?null:m.area;
            descendAt=Now+m.time;
            if(m.key==null){if(m.name!=null)plugin.Note(m.name+" isn't ready to go yet.");}
            else if(m.key!=Me)plugin.Note(m.name+" is taking everyone to the next floor. Press "+plugin.holdOn.Value+" to wait.");
        }
    }
}
