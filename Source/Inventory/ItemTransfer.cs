using System;
using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    internal static class ItemTransfer
    {
        internal static string Apply(Session session,string who,Parcel request,Parcel answer,Parcel patch)
        {
            var actor=session.people[who];
            if(actor.watching || session.Busy || actor.area==null || actor.area=="Load" || actor.area=="StartingScene" ||
                request.op=="drop" && actor.area!=request.area)return "Wait until the area loads.";

            var drops=session.farm.drops;
            var player=session.farm.players[who];
            var bag=new Backpack(player.personal[Native.bag]);
            if(request.op=="drop")
            {
                var item=session.native.Bag.itemDictionaryx.TryGet(request.item);
                bool here=request.mailbox?Session.AtHome(actor.area):actor.Near(request.x,request.y,2f);
                if(!here || !WorldItems.Allowed(item))return "Can't drop that here.";
                var drop=new Loot{id=Guid.NewGuid().ToString("N"),area=request.mailbox?Session.overflow:actor.area,owner=who,
                    item=request.item,x=request.x,y=request.y,quantity=request.count,landed=session.Now};
                if(!Place(drops,bag,drop,request.instance,item is FurnitureItem))return "Can't drop that here.";
            }
            else
            {
                if(request.key==null || !drops.TryGetValue(request.key,out var drop))return "Someone else already picked that up.";
                if(request.mailbox)
                {
                    if(actor.area!="MainScene" || !Session.CanCollect(drop,who))return "Couldn't pick that up.";
                }
                else if(!InReach(actor,who,drop,session.Now))return "Couldn't pick that up.";
                if(!bag.Add(drop) || !bag.Fits(session.native))return "Your bag is full.";
                drops.Remove(request.key);
            }
            answer.rows[Native.bag]=player.personal[Native.bag]=bag.ToString();
            answer.loot=patch.loot=drops;
            return null;
        }

        internal static bool InReach(Member actor,string who,Loot drop,float now) =>
            actor.area==drop.area && actor.Near(drop.x,drop.y,1.25f) && now-drop.landed>=(drop.owner==who?1.5f:.3f);

        internal static bool Place(Dictionary<string,Loot> drops,Backpack bag,Loot drop,string instance,bool furniture)
        {
            if(drops.Count>=2048 || !bag.Take(drop,instance,furniture))return false;
            var pile=furniture?null:drops.Values.FirstOrDefault(l=>l.area==drop.area && l.item==drop.item &&
                l.owner==drop.owner && Math.Abs(l.x-drop.x)<.4f && Math.Abs(l.y-drop.y)<.4f && l.quantity+drop.quantity<=9999);
            if(pile==null)drops.Add(drop.id,drop);
            else
            {
                pile.quantity+=drop.quantity;
                pile.landed=drop.landed;
            }
            return true;
        }
    }
}
