using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        // What we placed or picked up while the host was busy may not fit anymore, like a chair on ground that's taken now.
        // Put just those pieces back. Returns false if something else doesn't fit.
        bool PutPiecesBack(Parcel m)
        {
            Dictionary<int,JArray> layouts=null;
            bool clash=false;
            BagChanges bag=null;
            bool refused=m.name!=null && m.rows.ContainsKey(Native.bag);
            if(refused)
            {
                string before=native.last[Native.bag],now=native.Capture(Native.bag);
                if(before!=now)
                {
                    bag=new BagChanges(before,now);
                    if(!CancelBuildings(bag,m.rows[Native.bag]))return false;

                    // The shop reply doesn't list the things we placed after leaving it.
                    foreach(int row in native.scanOrder)
                    {
                        if(!Rows.Layout(row) || m.rows.ContainsKey(row))continue;
                        var old=native.last[row];
                        var current=native.Capture(row);
                        if(old==current)continue;
                        var changes=Rows.Of(row).merge.changes(row,old,current);
                        if(changes!=null)(layouts??=new Dictionary<int,JArray>()).Add(row,JArray.Parse(changes));
                    }
                }
            }
            foreach(var row in m.rows)
            {
                var merge=Rows.Of(row.Key).merge;
                if(merge==null)continue;
                string before=native.last[row.Key],now=native.Capture(row.Key);
                if(before==now)continue;
                var extra=merge.changes(row.Key,before,now);
                if(extra==null)continue;
                bool fits=merge.apply(row.Key,row.Value,extra)!=null;
                if(Rows.Layout(row.Key))
                {
                    (layouts??=new Dictionary<int,JArray>()).Add(row.Key,JArray.Parse(extra));
                    clash|=!fits;
                }
                // Someone may have sold an animal we just petted. That isn't worth taking anything back, unless it got something from the bag.
                else if(!fits && (m.name!=null || !Herd.Tracks(row.Key) || native.last[Native.bag]!=native.Capture(Native.bag)))return false;
            }
            if(layouts==null || !clash && !refused)return true;

            bag??=new BagChanges(native.last[Native.bag],native.Capture(Native.bag));
            var kept=layouts.ToDictionary(r=>r.Key,r=>new List<JToken>());
            bool all=true;
            foreach(var move in bag.Moves(layouts))
            {
                // A chair from a pickup that was refused can't stay where we put it next.
                if(move.All(e=>(!m.rows.TryGetValue(e.row,out var placed) ||
                    Rows.Of(e.row).merge.apply(e.row,placed,Native.Compact(new JArray(e.edit)))!=null) &&
                    !(refused && bag.Short(m.rows[Native.bag],e.edit))))
                    foreach(var (row,edit) in move)kept[row].Add(edit);
                else
                {
                    bag.Undo(move);
                    all=false;
                }
            }
            if(all)return true;

            foreach(var row in kept)
                Rewind(row.Key,row.Value.Count==0?native.last[row.Key]:
                    Rows.Of(row.Key).merge.apply(row.Key,native.last[row.Key],Native.Compact(new JArray(row.Value))));
            var item=native.Bag.currentItem;
            Rewind(Native.bag,bag.ToString());
            if (!m.rows.ContainsKey(Native.bag)) orders.RefreshBag(item);
            Touch(Native.bag);
            plugin.Note("That changed while you were working on it. Check it again.");
            return true;
        }

        // Only take back new barns. The player may have done other work since buying the plans.
        bool CancelBuildings(BagChanges bag,string returned)
        {
            const int row=Native.buildings;
            var missing=bag.MissingPlans(native.Bag,returned).ToList();
            if(missing.Count==0)return true;
            var now=JObject.Parse(native.Capture(row));
            var barns=(JArray)now["buildings"];
            var known=new HashSet<int>(JObject.Parse(native.last[row])["buildings"].Select(b=>(int)b["buildingId"]));
            foreach(string plan in missing)
            {
                var barn=barns.LastOrDefault(b=>(string)b["buildingItemId"]==plan && !known.Contains((int)b["buildingId"]));
                if(barn==null)return false;
                barn.Remove();
            }
            Rewind(row,Native.Compact(now));
            return true;
        }

        // We got our whole bag back from the host, who still counts the ingredients until the food is done.
        void KeepCooking()
        {
            string bag=native.last[Native.bag],left=Cooking.Without(bag);
            if(left==null)Cooking.Stop();
            else if(left!=bag)Rewind(Native.bag,left);
        }

        // Change our own copy without calling it the host's.
        void Rewind(int row,string json)
        {
            var known=native.last[row];
            native.Apply(row,json);
            native.last[row]=known;
        }
    }

    // What someone did to their bag, less the pieces they get back or have to give back.
    sealed class BagChanges
    {
        readonly string before;
        readonly JObject edits,items;

        internal BagChanges(string before,string after)
        {
            this.before=before;
            edits=JObject.Parse(BagEdits.Changes(Native.bag,before,after)??"{\"items\":{}}");
            items=(JObject)edits["items"];
        }

        static IEnumerable<JToken> Only(JToken these,JToken those) =>
            these.Where(p=>!those.Any(o=>(string)o["itemInstanceId"]==(string)p["itemInstanceId"] && (string)o["itemId"]==(string)p["itemId"]));

        static IEnumerable<JToken> Placed(JToken edit) => Only(edit[2],edit[1]);
        // Chopping a tree doesn't put it in the bag.
        static IEnumerable<JToken> Taken(int row,JToken edit) => Only(edit[1],edit[2]).Where(p=>row!=Native.fixtures || (string)p["itemInstanceId"]!="");

        // Taking a chair and putting it down somewhere else is one move, and has to stay or go as one.
        internal List<List<(int row,JToken edit)>> Moves(Dictionary<int,JArray> layouts)
        {
            var edits=layouts.SelectMany(r=>r.Value.Select(e=>(row:r.Key,edit:e))).ToList();
            var both=new HashSet<string>(edits.SelectMany(e=>Placed(e.edit)).SelectMany(Names));
            both.IntersectWith(edits.SelectMany(e=>Taken(e.row,e.edit)).SelectMany(Names));
            var moves=new List<(HashSet<string> names,List<(int row,JToken edit)> edits)>();
            foreach(var e in edits)
            {
                var names=new HashSet<string>(Placed(e.edit).Concat(Taken(e.row,e.edit)).SelectMany(Names).Where(both.Contains));
                var move=(names,edits:new List<(int row,JToken edit)>{e});
                foreach(var other in moves.Where(o=>o.names.Overlaps(names)).ToArray())
                {
                    move.names.UnionWith(other.names);
                    move.edits.InsertRange(0,other.edits);
                    moves.Remove(other);
                }
                moves.Add(move);
            }
            return moves.Select(x=>x.edits).ToList();
        }

        IEnumerable<string> Names(JToken piece)
        {
            var id=(string)piece["itemInstanceId"];
            if(id!="")yield return id;
            var name=(string)piece["itemId"];
            if(!(items[name] is JObject change) || !Numbered(change))yield return name;
        }

        internal void Undo(List<(int row,JToken edit)> move)
        {
            var loose=new Dictionary<string,int>();
            foreach(var (row,edit) in move)
            {
                foreach(var piece in Placed(edit))Return(piece,"lost",1,loose);
                foreach(var piece in Taken(row,edit))Return(piece,"gained",-1,loose);
            }
            foreach(var item in loose)
            {
                var change=(JObject)items[item.Key];
                int count=(int)change["count"];
                if(count*item.Value<0)change["count"]=count+item.Value;
            }
        }

        void Return(JToken piece,string list,int count,Dictionary<string,int> loose)
        {
            var name=(string)piece["itemId"];
            if(!(items[name] is JObject change))return; // it never was in the bag, or it's back where it was
            if(!Numbered(change))
            {
                loose[name]=(loose.TryGetValue(name,out int sum)?sum:0)+count;
                return;
            }
            var there=change[list].FirstOrDefault(p=>(string)p==(string)piece["itemInstanceId"]);
            if(there==null)return;
            there.Remove();
            change["count"]=(int)change["count"]+count;
        }

        // Furniture has a number for each piece. A planter only gets one once it's placed.
        static bool Numbered(JToken change) => change["lost"].Concat(change["gained"]).Any(p=>(string)p!="");

        internal IEnumerable<string> MissingPlans(Inventory bag,string returned)
        {
            foreach(var item in items.Properties())
            {
                int used=-(int)item.Value["count"];
                if(used<=0 || !(bag.itemDictionaryx.TryGet(item.Name) is BuildingItem))continue;
                int left=BagEdits.Held(returned,item.Name).count;
                for(int i=left;i<used;i++)yield return item.Name;
            }
        }

        // Whether this places something the bag never had.
        internal bool Short(string bag,JToken edit)
        {
            foreach(var piece in Only(edit[2],edit[1]))
            {
                var name=(string)piece["itemId"];
                if(!(items[name] is JObject change))continue;
                var (count,ids)=BagEdits.Held(bag,name);
                var id=(string)piece["itemInstanceId"];
                if(Numbered(change)?change["lost"].Any(p=>(string)p==id) && !ids.Contains(id):count+(int)change["count"]<0)return true;
            }
            return false;
        }

        public override string ToString() => BagEdits.Apply(Native.bag,before,Native.Compact(edits));
    }
}
