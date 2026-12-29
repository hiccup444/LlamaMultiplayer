using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    static class Cooking
    {
        static readonly AccessTools.FieldRef<ShoppingCart,List<Item>> ingredients=AccessTools.FieldRefAccess<ShoppingCart,List<Item>>("cookingIngredients");
        static readonly AccessTools.FieldRef<ShoppingCart,Recipe> recipe=AccessTools.FieldRefAccess<ShoppingCart,Recipe>("cookingRecipe");
        static ShoppingCart pan;

        static string before,after;

        // Keep ingredients in the saved bag until the dish is ready.
        internal static string Bag(Native native)
        {
            string now=native.Capture(Native.bag);
            if(before==null || !pan || ingredients(pan)==null)return now;
            var used=BagEdits.Changes(Native.bag,after,before);
            return now==after || used==null?before:BagEdits.Apply(Native.bag,now,used);
        }

        // An earlier order may have used the last ingredient.
        internal static string Without(string bag)
        {
            var used=before==null || !pan || ingredients(pan)==null?null:BagEdits.Changes(Native.bag,before,after);
            if(used==null)return bag;
            foreach(var item in ((JObject)JObject.Parse(used)["items"]).Properties())
                if(BagEdits.Held(bag,item.Name).count+(int)item.Value["count"]<0)return null;
            return BagEdits.Apply(Native.bag,bag,used);
        }

        internal static void Check(Native native,string known,string answer)
        {
            if(before==null || !pan || ingredients(pan)==null)return;
            string all=Bag(native);
            var since=BagEdits.Changes(Native.bag,known,all);
            if(Without(since==null?answer:BagEdits.Apply(Native.bag,answer,since))!=null)return;
            Stop();
            native.Apply(Native.bag,all);
        }

        // Closing the kitchen gives out the dish. Clear the recipe first.
        internal static void Stop()
        {
            before=null;
            recipe(pan)=new Recipe();
            pan.StopAllCoroutines();
            Native.Find<CanvasController>()?.closeAllCanvas();
        }

        [HarmonyPatch(typeof(ShoppingCart))]
        static class Started
        {
            // Closing the stove gives the dish straight away, even before the farm answers.
            static bool Ready(ShoppingCart cart,List<Item> parts)
            {
                if(ingredients(cart)!=null)return true;
                var s=Plugin.Current;
                before=s?.native.Capture(Native.bag);
                if(s==null || !s.Unconfirmed(Native.bag))return true;
                var bag=new Backpack(s.native.last[Native.bag]);
                if(parts!=null)
                {
                    foreach(var part in parts)
                        if(!bag.Take(new Loot{item=cart.source.KeyFor(part).Id,quantity=1},null,false))
                            return Wait(s);
                }
                else foreach(var pair in cart.shoppingCart.items)
                    if(!bag.Take(new Loot{item=s.native.Bag.KeyFor(pair.Key).Id,quantity=(int)pair.Value.count},null,false))
                        return Wait(s);
                return true;
            }

            static bool Wait(Session s)
            {
                s.plugin.Note("Wait for the last action to finish.");
                return false;
            }

            [HarmonyPrefix,HarmonyPatch("Cook")]
            static bool Cook(ShoppingCart __instance) => Ready(__instance,null);

            [HarmonyPrefix,HarmonyPatch("CookRecipe")]
            static bool Recipe(ShoppingCart __instance,List<Item> __1) => Ready(__instance,__1);

            [HarmonyPostfix,HarmonyPatch("BeginCooking")]
            static void Paid(ShoppingCart __instance)
            {
                pan=__instance;
                after=Plugin.Current?.native.Capture(Native.bag);
            }
        }

        // The bag can unload before we get the finished dish.
        internal static void Finish()
        {
            foreach(var cart in UnityEngine.Object.FindObjectsByType<ShoppingCart>(FindObjectsSortMode.None))
                if(ingredients(cart)!=null)cart.gameObject.SetActive(false);
        }

        [HarmonyPatch(typeof(Loader),"Load")]
        static class BeforeLoading
        {
            static void Prefix()
            {
                if(Plugin.Current!=null)Finish();
            }
        }
    }
}
