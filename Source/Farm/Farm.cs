using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Farmer
    {
        public Dictionary<int,string> personal=new Dictionary<int,string>();
        public string name;
        public string[] pins;
        public int[] requests;
        public int spouse=-1, fiance=-1, soloRun, lastVisit=-1;
        public int adopted, adoptedDay=-1; // their own adoptions, and when
        public HashSet<int> dates=new HashSet<int>();
        public Dictionary<int,string> relationships=new Dictionary<int,string>();

        internal Farmer Freeze()
        {
            var copy=(Farmer)MemberwiseClone();
            copy.personal=new Dictionary<int,string>(personal);
            if(sharedKids!=null)copy.sharedKids=new Dictionary<int,Parent>(sharedKids);
            copy.relationships=new Dictionary<int,string>(relationships);
            copy.dates=new HashSet<int>(dates);
            return copy;
        }
        internal bool Friend(int slot)
        {
            if(!relationships.TryGetValue(slot,out var json))return false;
            var level=(FriendshipLevelId)((int?)JObject.Parse(json)["friendshipLevelId"]??0);
            return level>=FriendshipLevelId.FiveHearts && level!=FriendshipLevelId.None;
        }

        internal void Romance(string json)
        {
            var p=JObject.Parse(json);
            int status=(int)p["married"];
            spouse=status==3 ? (int)p["marriedCharId"] : -1;
            fiance=status==2 ? (int)p["engagedCharId"] : -1;
            dates=p["datingCharId"]?.ToObject<HashSet<int>>() ?? new HashSet<int>();
            name=(string)p["playerName"];
        }

        internal bool SameRomance(Farmer next) => spouse==next.spouse && fiance==next.fiance && dates.SetEquals(next.dates);

        internal bool UpdateRomance(Farmer next)
        {
            bool changed=!SameRomance(next);
            spouse=next.spouse;
            fiance=next.fiance;
            dates=next.dates;
            name=next.name;
            return changed;
        }
    }

    internal sealed partial class Farm
    {
        public int schema=1;
        public string id=Guid.NewGuid().ToString("N"),host,build,title;
        public Dictionary<int,string> shared=new Dictionary<int,string>();
        public Dictionary<string,Farmer> players=new Dictionary<string,Farmer>();
        public List<Couple> couples=new List<Couple>();
        public Dictionary<string,Loot> drops=new Dictionary<string,Loot>();
        public Dictionary<int,long> revisions=new Dictionary<int,long>();
        public string delays;
        public string[] layout;
        public HashSet<string> banned=new HashSet<string>();
        public AdoptionProgress adoptions;
        public int[] awayFromHome;
        public int deepest,seed,groupRun;
        public bool inForest;
        public Dictionary<string,string> rules;
        public long revision;
        internal int savedDay; // day shown in the load list
        internal string recovered; // when the backup we're using was written

        internal Farm Freeze()
        {
            var copy=(Farm)MemberwiseClone();
            copy.shared=new Dictionary<int,string>(shared);
            copy.revisions=new Dictionary<int,long>(revisions);
            copy.rules=rules==null?null:new Dictionary<string,string>(rules);
            copy.banned=new HashSet<string>(banned);
            copy.paidAwards=paidAwards==null?null:new HashSet<string>(paidAwards);
            copy.players=players.ToDictionary(p=>p.Key,p=>p.Value.Freeze());
            copy.couples=new List<Couple>(couples);
            copy.payments=payments.Select(p=>p.Freeze()).ToList();
            copy.drops=drops.ToDictionary(p=>p.Key,p=>p.Value.Freeze());
            return copy;
        }
        internal bool Taken(int npc,string except)
        {
            return npc>=0 && players.Any(pair=>pair.Key!=except &&
                (pair.Value.spouse==npc || pair.Value.fiance==npc));
        }

        internal bool CanChange(string who,Farmer next)
        {
            Farmer before=players[who];
            if(Committed(who) && (next.fiance>=0 || next.spouse>=0 || !next.dates.IsSubsetOf(before.dates)))return false;
            return !Taken(next.spouse,who) && !Taken(next.fiance,who) &&
                next.dates.All(id=>before.dates.Contains(id) || !Taken(id,who));
        }

        internal long Revision(int row) => revisions.TryGetValue(row,out long v) ? v : 0;
        readonly Dictionary<int,long> whole=new Dictionary<int,long>(); // the last revision that wasn't sent out as edits

        internal void Set(int row,string json,bool edits=false)
        {
            shared[row]=json;
            revisions[row]=++revision;
            if(!edits)whole[row]=revision;
        }

        // Whether someone at this revision was sent every later change as edits.
        internal bool OnlyEdits(int row,long since) => since>=(whole.TryGetValue(row,out long last)?last:0);

        internal string Row(Farmer farmer,int index)
        {
            if(farmer.personal.TryGetValue(index,out var mine))
            {
                if(index==Native.player && adoptions!=null)
                    return adoptions.WithTotals(mine,farmer,(int)JObject.Parse(shared[Native.clock])["days"]);
                return mine;
            }
            string row=shared[index];
            return farmer.relationships.TryGetValue(index,out var flags)?Native.Combine(row,flags):row;
        }

        internal Dictionary<int,string> View(string who)
        {
            var rows=new Dictionary<int,string>(shared);
            var player=players[who];
            foreach(var pair in player.personal) rows[pair.Key]=Row(player,pair.Key);
            foreach(int index in player.relationships.Keys)rows[index]=Row(player,index);
            if(player.pins!=null && player.pins.Length!=0)rows[Native.jobs]=QuestBoard.WithPins(rows[Native.jobs],player.pins);
            if(player.requests!=null && player.requests.Length!=0)
                rows[Native.requests]=RequestBoard.WithPins(rows[Native.requests],player.requests);
            return rows;
        }
    }
}
