using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        // Keep the same drop id and furniture instance through a save.
        const string lostShelf="#lost";
        internal const string overflow="#overflow";
        const float lostAfter=60; // seconds, long enough to reconnect
        const float lostCheck=5; // seconds
        readonly Dictionary<string,float> emptySince=new Dictionary<string,float>();
        readonly Dictionary<string,string> fledFrom=new Dictionary<string,string>(); // everyone on a goose chase, and their floor
        readonly List<string> floors=new List<string>();
        float nextLost;

        static bool Closes(string area) => area!=null && (area.StartsWith("Forest#") || area=="GeeseMiniGame");

        void VisitFloor(string who,string from,string next)
        {
            if(next!=null)emptySince.Remove(next);
            if(next=="GeeseMiniGame" && Closes(from))fledFrom[who]=from;
            else if(next!="GeeseMiniGame")fledFrom.Remove(who);
        }

        void TickLost()
        {
            if(Now<nextLost || skipping)return;
            nextLost=Now+lostCheck;
            floors.Clear();
            floors.AddRange(farm.drops.Values.Select(d=>d.area).Where(Closes).Distinct());
            foreach(string old in emptySince.Keys.Except(floors).ToArray())emptySince.Remove(old);
            for(int i=floors.Count-1;i>=0;i--)
            {
                string floor=floors[i];
                // They'll be back on their floor after the chase.
                if(people.Values.Any(p=>p.area==floor) || fledFrom.ContainsValue(floor))emptySince.Remove(floor);
                else if(!emptySince.TryGetValue(floor,out float since))emptySince[floor]=Now;
                else if(Now-since>=lostAfter)continue;
                floors.RemoveAt(i);
            }
            BringBack();
        }

        // Nobody can be on a maze floor when the farm is loaded.
        void BringBackAll()
        {
            floors.Clear();
            floors.AddRange(farm.drops.Values.Select(d=>d.area).Where(Closes).Distinct());
            BringBack();
        }

        void BringBack()
        {
            if(floors.Count==0)return;
            var left=farm.drops.Values.Where(d=>floors.Contains(d.area)).ToList();
            foreach(var drop in left)
            {
                drop.area=lostShelf;
                drop.x=drop.y=0;
            }
            foreach(string floor in floors)emptySince.Remove(floor);
            var m=new Parcel{op="lost",loot=farm.drops,count=left.Sum(d=>d.quantity)};
            Broadcast(m);
            LostItems(m);
        }

        [FromHost("lost")]
        void LostItems(Parcel m)
        {
            ground.visible=m.loot;
            if(running && !Watching)plugin.Note((m.count==1?"An item":m.count+" items")+" left in the maze can be picked up at the farm mailbox.");
        }

        internal static bool CanCollect(Loot drop,string who) => drop.area==lostShelf || drop.area==overflow && drop.owner==who;

        internal IEnumerable<Loot> Unclaimed() => ground.visible.Values.Where(d=>CanCollect(d,Me));

        internal void Collect(string id)
        {
            if(!running || area!="MainScene" || Watching)return;
            if(!ground.visible.TryGetValue(id,out var drop) || !CanCollect(drop,Me))
            {
                plugin.Note("Someone else already picked that up.");
                return;
            }
            orders.Place(new Parcel { op = "pickup", key = id, mailbox = true });
        }
    }
}
