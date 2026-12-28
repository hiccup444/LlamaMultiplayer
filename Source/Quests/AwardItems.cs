using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Farm
    {
        // A bag that left with its farmer doesn't count, or the exhibit could stay empty for good.
        internal bool Holds(string item,ICollection<string> here)
        {
            if(drops.Values.Any(d=>d.item==item))return true;
            foreach(string who in here)
                if(players[who].personal.TryGetValue(Native.bag,out var bag) && ((JArray)JObject.Parse(bag)["itemString"]["keys"]).Any(k=>(string)k==item))return true;
            return JObject.Parse(shared[Native.chests]).DescendantsAndSelf().OfType<JValue>().Any(v=>v.Type==JTokenType.String && (string)v==item);
        }
    }

    internal sealed partial class Session
    {
        const float promiseTime=30; // seconds to get the item and tell us
        readonly Dictionary<string,(string who,float until)> promisedItems=new Dictionary<string,(string,float)>();
        string awardItem;

        // The game gives every farmer the museum's award items. The farm only needs one of each.
        bool Promise(string who,string item)
        {
            if(farm.Holds(item,people.Keys))return false;
            if(promisedItems.TryGetValue(item,out var promise) && Now<promise.until && people.ContainsKey(promise.who))return promise.who==who;
            promisedItems[item]=(who,Now+promiseTime);
            return true;
        }

        internal bool MayTakeAward(string item)
        {
            if(!running || pending)return false;
            if(Hosting)return Promise(Me,item);
            if(awardItem==item)
            {
                awardItem=null;
                return true;
            }
            AskHost(new Parcel{op="awardItem",item=item});
            return false;
        }

        [FromGuest("awardItem")]
        void AskedForAward(string who,Parcel m)
        {
            if(running && Promise(who,m.item))Send(who,new Parcel{op="awardItem",item=m.item});
        }

        // The game looks again within five seconds.
        [FromHost("awardItem")]
        void AwardItem(Parcel m) => awardItem=m.item;
    }

    [HarmonyPatch(typeof(AwardsTriggers),"TryGrantMuseumItem")]
    static class OneAwardItem
    {
        static bool Prefix(AwardsTriggers __instance,MuseumPaintingSO exhibit,bool earned)
        {
            var s=Plugin.Current;
            if(s==null || !earned || exhibit==null || exhibit.items==null || exhibit.items.Count==0)return true;
            var wanted=exhibit.items[0];
            if(wanted.given>=wanted.wanted || !__instance.itemDictionary.itemDict.TryGetValue(wanted.itemId,out var item) || s.native.Bag.items.ContainsKey(item))return true;
            return s.MayTakeAward(item.Id);
        }
    }
}
