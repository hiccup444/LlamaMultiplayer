using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(ShoppingCart), "MakePurchase")]
    sealed class Checkout
    {
        internal readonly ShoppingCart cart;
        readonly Dictionary<string, int> quantities;

        Checkout(ShoppingCart cart)
        {
            this.cart = cart;
            quantities = cart.shoppingCart.items.ToDictionary(row => row.Key.Id, row => (int)row.Value.count);
        }

        static bool Prefix(ShoppingCart __instance)
        {
            var session = Plugin.Current;
            if (session == null || !session.running || !__instance.isActiveAndEnabled || __instance.cook) return true;
            var items = __instance.shoppingCart.items;
            if (items.Count == 0 || !items.Keys.All(Session.Regular)) return true;

            var order = new Checkout(__instance);
            session.orders.Place(new Parcel { op = "buy", data = Wire.Json(order.quantities) }, order);
            return false;
        }

        internal void Empty()
        {
            if (!cart || !cart.isActiveAndEnabled || !cart.shoppingCart) return;
            // They may have started another order while the host was answering.
            var items = cart.shoppingCart.items;
            if (items.Count != quantities.Count) return;
            foreach (var row in items)
                if (!quantities.TryGetValue(row.Key.Id, out var count) || count != row.Value.count) return;
            cart.Empty();
        }
    }
}
