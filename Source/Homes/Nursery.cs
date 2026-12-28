using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Farmer
    {
        // A bag or mail change can already be on its way when the other parent picks the name.
        internal void KeepBaby(Dictionary<int,string> edits)
        {
            edits.Remove(nursery);
            if(edits.TryGetValue(Native.player,out var row))
            {
                var player=JObject.Parse(row);
                player["childrenCharId"]=JObject.Parse(personal[Native.player])["childrenCharId"];
                edits[Native.player]=Native.Compact(player);
            }
            if(namingParent!=null || !edits.TryGetValue(Native.mailbox,out var box))return;
            var changed=new JObject();
            var letters=JObject.Parse(Plugin.Current.native.letters.Pack(personal[Native.mailbox]))["letters"];
            for(int i=65;i<=67;i++)
            {
                string key=i.ToString();
                if(letters[key]!=null)changed[key]=letters[key];
            }
            edits[Native.mailbox]=Letters.Merge(Native.mailbox,box,Native.Compact(changed));
        }
    }

    internal sealed partial class Session
    {
        int nurseryDay=-1,nurseryVersion;

        // Only switch once the baby is due. An absent spouse shouldn't hold up the birth.
        void CheckNurseries()
        {
            nurseryDay=Today;
            foreach(string id in people.Keys)
            {
                var parent=farm.players[id];
                string owner=parent.namingParent;
                if(owner==null || people.ContainsKey(owner) || Today<parent.dueDay ||
                    !farm.players.TryGetValue(owner,out var other) || other.otherParent!=id)continue;
                parent.namingParent=other.namingParent=id;
                Tell(id,new Parcel{op="nameBaby",key=id});
            }
        }

        [FromHost("nameBaby",true)]
        void PickName(Parcel m)
        {
            namingParent=m.key;
            FamilyMorning();
        }
    }
}
