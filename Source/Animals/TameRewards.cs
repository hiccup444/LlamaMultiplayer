using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    static class TameRewards
    {
        // Both farmers can think they found the fifth species. Whoever finishes second found the sixth.
        internal static void Check(Native native,Dictionary<int,string> rows,Dictionary<int,string> merged,Parcel answer)
        {
            if(!rows.TryGetValue(Native.player,out var player) || !merged.TryGetValue(Native.money,out var balance))return;
            var change=rows[Native.herd];
            if(!change.Contains("\"types\""))return;
            var herd=JObject.Parse(change);
            if(!(herd["types"] is JArray seen))return;
            var known=((Animals)native.game.objects[Native.herd]).unlockedTypes;
            var wild=JObject.Parse(rows[Native.wildAnimals]);
            int count=known.Count,extra=0;
            var found=new HashSet<Type>();
            foreach(var pet in herd.Properties())
            {
                if(pet.Name=="types" || pet.Value[0].Type!=JTokenType.Null || wild[pet.Name]?[1]?.Type!=JTokenType.Null)continue;
                var kind=(Type)(int)pet.Value[1]["type"];
                if(known.Contains(kind) || !found.Add(kind))continue;
                count++;
            }
            for(int i=0;i<found.Count;i++)
                extra+=GameWideSettings.Earned((count-i)*300)-GameWideSettings.Earned((seen.Count-i)*300);
            if(extra<=0)return;

            var wallet=JObject.Parse(balance);
            wallet["initialValue"]=(float)wallet["initialValue"]+extra;
            merged[Native.money]=answer.rows[Native.money]=Native.Compact(wallet);
            var farmer=JObject.Parse(player);
            farmer["earnedMoney"]=(float)farmer["earnedMoney"]+extra;
            farmer["totalEarnedMoney"]=(float)farmer["totalEarnedMoney"]+extra;
            rows[Native.player]=answer.rows[Native.player]=Native.Compact(farmer);
        }
    }
}
