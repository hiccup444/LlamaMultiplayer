using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Farm
    {
        public HashSet<string> paidAwards; // null on farms from before we kept track

        static IEnumerable<string> Unlocked(Farmer farmer) => farmer.personal.TryGetValue(Native.awards,out var json) ?
            JObject.Parse(json)["unlocked"].Select(a=>(string)a["id"]).Where(id=>!string.IsNullOrEmpty(id)) : Enumerable.Empty<string>();

        // Whatever somebody already has was paid for when they got it.
        internal void CountAwards()
        {
            if(paidAwards==null)paidAwards=new HashSet<string>(players.Values.SelectMany(Unlocked));
        }

        // The achievements the farm hasn't been paid for, and who got each one first.
        internal Dictionary<string,string> UnpaidAwards()
        {
            var owed=new Dictionary<string,string>();
            foreach(var player in players)
                foreach(string id in Unlocked(player.Value))
                    if(!paidAwards.Contains(id) && !owed.ContainsKey(id))owed[id]=player.Key;
            return owed;
        }
    }

    internal sealed partial class Session
    {
        internal bool awardsChanged=true;

        // Everyone gets the achievement and its reputation. The money goes to the farm once, as it does alone.
        void PayAwards()
        {
            if(!awardsChanged || pending || SceneTransition.transitionInProgress)return;
            var catalog=AwardsController.Instance?.catalog;
            if(!catalog)return;
            awardsChanged=false;
            bool paid=false;
            foreach(var award in farm.UnpaidAwards())
            {
                farm.paidAwards.Add(award.Key);
                float money=GameWideSettings.Earned(catalog.Get(award.Key)?.moneyReward??0);
                if(money<=0)continue;
                hero.playerMoney.initialValue+=money;
                paid=true;
                if(award.Value==Me)ShowAward(money);
                else if(people.ContainsKey(award.Value))Send(award.Value,new Parcel{op="award",data=Wire.Json(money)});
            }
            // The next save has to include the money along with the list.
            if(paid)Scan(true);
        }

        [FromHost("award",needsFarm:true)]
        void AwardPaid(Parcel m) => ShowAward(Wire.Read<float>(m.data));

        void ShowAward(float money) => plugin.Note($"Your achievement earned the farm ${money:N0}.");
    }

    // The game also looks while the farm is still loading. That would count an achievement twice.
    [HarmonyPatch(typeof(AwardsTriggers),"Evaluate")]
    static class AwardsAfterLoading
    {
        static bool Prefix() => Plugin.Current==null || Plugin.Current.running;
    }

    [HarmonyPatch(typeof(AwardsController),"QueueReward")]
    static class AwardMoney
    {
        static bool Prefix(AwardDefinition def,Queue<AwardDefinition> ___pendingRewards)
        {
            if(Plugin.Current==null || def==null)return true;
            if(def.reputationReward>0)___pendingRewards.Enqueue(new AwardDefinition{id=def.id,reputationReward=def.reputationReward});
            return false;
        }
    }
}
