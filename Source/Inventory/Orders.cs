using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const int maxCartItems = 256, maxStack = 9_999;

        internal static bool Regular(Item item) => item && !(item is ClothingItem) &&
            !(item is FurnitureItem) && item.itemCategory != ItemCategory.InventoryBoost && item.cost > 0;

        string Buy(string who, Parcel request, Backpack bag)
        {
            var order = Wire.Read<Dictionary<string, int>>(request.data);
            if (order == null || order.Count == 0 || order.Count > maxCartItems) return "Check your cart.";
            double total = 0;
            foreach (var pair in order)
            {
                var item = native.Bag.itemDictionaryx.TryGet(pair.Key);
                if (!Regular(item) || pair.Value < 1 || pair.Value > maxStack) return "Check your cart.";
                total += (double)item.cost * pair.Value;
                if (!bag.Add(new Loot { item = item.Id, quantity = pair.Value })) return "Your bag is full.";
            }
            if (!bag.Fits(native)) return "Your bag is full.";
            var wallet = (FloatValue)native.game.objects[Native.money];
            if (!(total <= wallet.initialValue)) return "The farm can't afford that.";
            float before = wallet.initialValue;
            wallet.initialValue -= (float)total;
            if (order.Count == 1)
            {
                var bought = order.First();
                Record(who, before, wallet.initialValue, bought.Key, bought.Value, null);
            }
            else Record(who, before, wallet.initialValue, null, 0, "Several items");
            return null;
        }

        string Tend(Parcel request, Backpack bag, Parcel answer)
        {
            var boxes = (PlantBoxState)native.game.objects[Native.boxes];
            if (request.key == null || !boxes.plantBoxDictionary.TryGetValue(request.key, out var box) ||
                request.count < 0 || request.count >= box.slots.Count) return "That planter moved.";
            var slot = box.slots[request.count];
            if (request.op == "plant")
            {
                var seed = native.Bag.itemDictionaryx.TryGet(request.item) as SeedItem;
                if (!seed || !slot.IsEmpty) return "That spot is taken.";
                if (!bag.Take(new Loot { item = seed.Id, quantity = 1 }, null, false)) return "Check your seeds.";
                slot.seedId = seed.Id;
                slot.daysGrown = 0;
            }
            else
            {
                var seed = slot.IsEmpty ? null : native.Bag.itemDictionaryx.TryGet(slot.seedId) as SeedItem;
                if (!seed || !seed.IsReady(slot.daysGrown) || !seed.resultItem) return "Nothing to harvest yet.";
                if (!bag.Add(new Loot { item = seed.resultItem.Id, quantity = seed.resultCount }) || !bag.Fits(native))
                    return "Your bag is full.";
                answer.item = seed.resultItem.Id;
                slot.Clear();
                ((ObjectRetrievalStatuses)native.game.objects[Native.flags]).SetStatus("mailEvt.Harvest");
            }
            return null;
        }

        string Fulfil(string who, Parcel request, Farmer player, Parcel answer, Parcel patch)
        {
            if (paused || skipping || !hero || request.area == null || request.area != people[who].area) return "Try again after loading.";
            var bag = new Backpack(player.personal[Native.bag]);
            string error = request.op == "buy" ? Buy(who, request, bag) : Tend(request, bag, answer);
            if (error != null) return error;
            int row = request.op == "buy" ? Native.money : Native.boxes;
            string json = native.Capture(row);
            farm.Set(row, json);
            native.last[row] = patch.rows[row] = answer.rows[row] = json;
            patch.previous[row] = answer.previous[row] = farm.Revision(row);
            answer.rows[Native.bag] = player.personal[Native.bag] = bag.ToString();
            answer.key = request.op;
            if (who != Me) RefreshWorld(row);
            return null;
        }

        internal static bool AtHome(string place) => place == "MainScene" || Buildings.Entered(place) >= 0;

        internal void Drop(int quantity)
        {
            if (!FreeToMove() || InventoryHotBar.MenusSuppressing()) return;
            var bag = native.Bag;
            Drop(bag.currentItem, bag.currentitemInstanceId, quantity);
        }

        internal void Drop(Item item, string instance, int quantity)
        {
            if (!running || !hero || SceneTransition.transitionInProgress) return;
            if (!WorldItems.Allowed(item)) { plugin.Note("Hold an item you can drop."); return; }
            if (quantity < 1 || native.Bag.CountOf(item, instance ?? "") < quantity)
            {
                plugin.Note("Check how many you still have.");
                return;
            }
            var here = WorldItems.Landing(hero);
            if (!here.HasValue) { plugin.Note("Move to an open spot."); return; }
            orders.Place(new Parcel
            {
                op = "drop", item = item.Id, count = quantity, instance = instance,
                x = here.Value.x, y = here.Value.y
            });
        }

        static readonly AccessTools.FieldRef<PlantBox, PlantBoxData> boxData =
            AccessTools.FieldRefAccess<PlantBox, PlantBoxData>("data");

        internal static void RefreshPlanters()
        {
            ClearQuestion.Look();
            foreach (var box in UnityEngine.Object.FindObjectsByType<PlantBox>(FindObjectsSortMode.None))
                if (box.isActiveAndEnabled && boxData(box) != null && box.plantBoxState.plantBoxDictionary.ContainsKey(box.itemInstanceId))
                    box.OnDayChanged();
        }

        internal void RefreshMoney()
        {
            if (!hero) return;
            var shop = SceneLookup.One<BuySellAnimal>();
            if (!shop) return;
            var text = Loc.Format("ui.money_display", hero.playerMoney.initialValue);
            if (shop.playerMoneyText) shop.playerMoneyText.text = text;
            if (shop.topbarMoney) shop.topbarMoney.text = text;
        }
    }

    [HarmonyPatch(typeof(PlantBox), "Plant")]
    static class Sow
    {
        static bool Prefix(PlantBox __instance, int slotIndex, SeedItem seed)
        {
            var session = Plugin.Current;
            if (session == null || !session.running) return true;
            session.orders.Place(new Parcel { op = "plant", key = __instance.itemInstanceId, item = seed.Id, count = slotIndex });
            return false;
        }
    }

    [HarmonyPatch(typeof(PlantBox), "Harvest")]
    static class Pick
    {
        static bool Prefix(PlantBox __instance, int slotIndex)
        {
            var session = Plugin.Current;
            if (session == null || !session.running) return true;
            session.orders.Place(new Parcel { op = "harvest", key = __instance.itemInstanceId, count = slotIndex });
            return false;
        }
    }

    // Someone else may replant the spot while the game asks about clearing it.
    [HarmonyPatch(typeof(PlantBox), "OnSecondary")]
    static class ClearQuestion
    {
        internal static Func<bool> same;
        static Action look;

        static void Prefix(PlantBox __instance, int slotIndex)
        {
            if (Plugin.Current?.running != true) return;
            string id = __instance.itemInstanceId;
            var boxes = __instance.plantBoxState.plantBoxDictionary;
            string Seed() => boxes.TryGetValue(id, out var box) ? box.slots[slotIndex].seedId : null;
            string seed = Seed();
            bool replanted = false;
            look = () => replanted |= Seed() != seed;
            same = () => !replanted && Seed() == seed;
        }
        static void Finalizer() => same = null;

        // The same kind of seed can go back in before they answer.
        internal static void Look() => look?.Invoke();
    }

    [HarmonyPatch(typeof(CanvasController), "InitiateConfirmation")]
    static class ClearAnswer
    {
        static void Prefix(ref Action onConfirm)
        {
            var same = ClearQuestion.same;
            var clear = onConfirm;
            if (same == null || clear == null) return;
            onConfirm = () => { if (same()) clear(); else Plugin.Current?.plugin.Note("That planter already changed."); };
        }
    }
}
