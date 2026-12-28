using System;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Farmer
    {
        public int home;
    }

    internal sealed class Address
    {
        public string owner,name,partner;
        public int spouse;
    }

    internal sealed partial class Farm
    {
        internal bool MoveIn(string who,int door)
        {
            if(who==host || door<1 || door>Homes.Count || !players.TryGetValue(who,out var f) ||
                f.home!=0 || players.Values.Any(p=>p.home==door))return false;
            f.home=door;
            return true;
        }
    }

    internal sealed partial class Session
    {
        internal Address[] homes;
        internal void RerouteFamily()
        {
            schedules=true;
            FamilyChanged();
        }

        internal void Addresses()
        {
            homes=new Address[Homes.Count+1];
            foreach(var pair in farm.players)
            {
                var f=pair.Value;
                if(f.home==0 && pair.Key!=farm.host)continue;
                homes[f.home]=new Address{owner=pair.Key,name=f.name,spouse=f.spouse};
            }
            foreach(var c in farm.couples)
            {
                if(c.home==null || c.status!=Relationship.Married || !farm.players.TryGetValue(c.home,out var owner))continue;
                var address=homes[owner.home];
                if(address?.owner!=c.home)continue;
                address.partner=c.Other(c.home);
                address.name+=" & "+c.Name(address.partner);
            }
        }

        internal void ClaimHome(int door)=>AskHost(new Parcel{op="moveIn",count=door});

        [FromGuest("moveIn")]
        void MoveIn(string who,Parcel m)
        {
            if(!people.ContainsKey(who))return;
            if(ChangingDay || leavingFarm || paused || !farm.MoveIn(who,m.count))
            {
                Send(who,new Parcel{op="tell",data="That house isn't available."});
                return;
            }
            schedules=true;
            Roster();
            Store();
            Send(who,new Parcel{op="movedIn",count=m.count});
        }

        [FromHost("movedIn",true)]
        void Settled(Parcel m)
        {
            plugin.Note("Your mail will come here now.");
            if(area=="MainScene" && hero && !Watching && !plugin.ui.open &&
                Vector2.Distance(hero.transform.position,Street.Door(m.count))<4)Homes.Visit(m.count);
        }
    }

    internal sealed partial class Native
    {
        internal void StartHomes()
        {
            var all=(PlacedBuildings)game.objects[buildings];
            var original=all.GetBuilding(1000);
            if(original==null)return;
            var plan=JsonUtility.FromJson<PlacedBuildings.Mutable>(defaults[buildings]).buildings.Find(b=>b.buildingId==1000);
            var layout=JObject.Parse(defaults[fixtures])["sceneToPlacedItems"];
            int front=Array.FindIndex(layout["keys"].ToObject<string[]>(),k=>k=="PlayerHouse");
            var furniture=(PlacedItems)game.objects[fixtures];
            for(int i=1;i<=Homes.Count;i++)
            {
                if(all.GetBuilding(Homes.Id(i))!=null)continue;
                var house=(PlacedBuilding)plan.Clone();
                house.buildingId=Homes.Id(i);
                house.buildingName="Cottage "+i;
                house.itemPosition=Street.Door(i)+Vector2.up;
                if(Homes.Name(i)!=null)house.upgrade=original.upgrade;
                all.m.buildings.Add(house);
                if(front<0)continue;
                // Only use starter furniture. A copied farm can have a full chest beside the bed.
                foreach(var item in layout["values"][front]["placedItems"])
                {
                    var piece=JsonUtility.FromJson<PlacedItem>(Compact(item));
                    var id=Guid.NewGuid().ToString("N");
                    furniture.Add(Homes.Room(i),piece.itemId,piece.itemPosition,piece.direction,id,piece.metadata);
                }
            }
        }
    }
}
