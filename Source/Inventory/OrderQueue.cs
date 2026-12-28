using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class OrderQueue
    {
        const float retrySeconds = 1, fullBagSeconds = 5;

        readonly Session session;
        readonly Native native;
        readonly Dictionary<int, string> sent;
        Parcel queued, promised;
        Checkout checkout, queuedCheckout;

        internal bool checkSpace;
        float nextBagCheck;
        Item spilled;
        int spilledCount, spilledLeft;

        internal OrderQueue(Session session, Dictionary<int, string> sent)
        {
            this.session = session;
            native = session.native;
            this.sent = sent;
        }

        internal void Place(Parcel request, Checkout order = null)
        {
            if (session.Busy || session.leavingFarm || queued != null ||
                order != null && order.cart == checkout?.cart)
            {
                session.plugin.Note("Wait for the last action to finish.");
                return;
            }

            request.area = session.area;
            if (!session.pending) session.Scan(true);
            if (!session.pending)
            {
                checkout = order;
                session.Action(request);
                return;
            }

            queued = request;
            queuedCheckout = order;
            // A purchase or pickup will replace the whole bag.
            string known = sent.TryGetValue(Native.bag, out var bag) ? bag : native.last[Native.bag];
            if (sent.Count > 0 && promised == null && known == native.Capture(Native.bag)) TakeOut(request);
        }

        internal void Settle(Parcel reply)
        {
            if (promised == null) return;
            bool waiting = queued == promised;
            if (reply.name != null && !reply.rows.ContainsKey(Native.bag)) PutBack();
            if (reply.name != null || !waiting) promised = null;
        }

        internal void UpdateCart(Parcel reply)
        {
            if (reply.key == "buy")
            {
                checkout?.Empty();
                if (reply.name == null) session.plugin.Note("Purchased.");
            }
            checkout = null;
        }

        internal void Next(bool failed)
        {
            if (queued == null) return;
            bool cancelled = failed || queued.area != session.area || session.paused;
            if (!cancelled && queued != promised && !session.BagReady()) return;
            var request = queued;
            var order = queuedCheckout;
            queued = null;
            queuedCheckout = null;
            if (cancelled)
            {
                if (request == promised)
                {
                    PutBack();
                    promised = null;
                }
                return;
            }

            if (UsesItem(request) && request != promised)
            {
                var item = native.Bag.itemDictionaryx.TryGet(request.item);
                if (native.Bag.CountOf(item, request.instance ?? "") < Quantity(request))
                {
                    session.plugin.Note("Check how many you still have.");
                    return;
                }
            }
            checkout = order;
            session.Action(request);
        }

        static bool UsesItem(Parcel request) => request.op == "drop" || request.op == "plant";

        // Planting uses count for the slot.
        static int Quantity(Parcel request) => request.op == "plant" ? 1 : request.count;

        // Otherwise a chair can be dropped and placed while the host answers.
        internal void TakeOut(Parcel request)
        {
            if (request == promised || !UsesItem(request)) return;
            promised = request;
            var item = native.Bag.itemDictionaryx.TryGet(request.item);
            var heldItem = native.Bag.currentItem;
            for (int left = Quantity(request); left > 0; left--)
                native.Bag.Removeitem(item, request.instance ?? "");
            native.last[Native.bag] = native.Capture(Native.bag);
            if (sent.ContainsKey(Native.bag)) sent[Native.bag] = native.last[Native.bag];
            RefreshBag(heldItem);
        }

        void PutBack()
        {
            var item = native.Bag.itemDictionaryx.TryGet(promised.item);
            native.Bag.AddItem(item, Quantity(promised), promised.instance ?? "");
            checkSpace = true;
            RefreshBag(null);
        }

        // Two pickups can fill the same last slot.
        internal void CheckBag()
        {
            if (!checkSpace || session.Now < nextBagCheck || session.pending ||
                queued != null || promised != null || !session.FreeToMove()) return;
            checkSpace = false;
            nextBagCheck = session.Now + retrySeconds;
            if (spilled)
            {
                if (native.Bag.CountOf(spilled, "") <= spilledLeft)
                    session.plugin.Note($"Your bag was full. Check the farm mailbox for {spilledCount} {spilled.DisplayName}.");
                spilled = null;
            }
            var inventory = native.Bag;
            if (inventory.SlotsUsed((ItemState)native.game.objects[Native.items]) <= inventory.maxInventorySize) return;

            checkSpace = true;
            if (!Session.AtHome(session.area)) return;
            var bag = new Backpack(native.Capture(Native.bag));
            foreach (var id in bag.Newest())
            {
                var item = inventory.itemDictionaryx.TryGet(id);
                if (!WorldItems.Allowed(item) || item == inventory.currentItem) continue;
                string piece = item is FurnitureItem ? bag.LastPiece(id) : "";
                int count = (int)inventory.CountOf(item, "");
                spilledCount = piece != "" ? 1 : count;
                spilledLeft = count - spilledCount;
                spilled = item;
                Place(new Parcel { op = "drop", mailbox = true, item = id, count = spilledCount, instance = piece });
                return;
            }
            // They might be holding the only thing we can move.
            nextBagCheck = session.Now + fullBagSeconds;
        }

        internal void RefreshBag(Item heldItem)
        {
            var hero = session.hero;
            if (!hero || !hero.playerMenu) return;
            var book = hero.playerMenu.GetComponent<PlayerInformation>();
            if (!book) return;
            if (heldItem && native.Bag.currentItem != heldItem)
            {
                if (heldItem is BuildingItem) Construction.CancelPlans();
                book.UnSelectCurItem();
                hero.SetUnhold();
            }
            if (book.inventoryHotBar && book.inventoryHotBar.isActiveAndEnabled) book.inventoryHotBar.Refresh();
            if (book.inventoryListView.activeInHierarchy) book.ReloadInventory(false);
        }
    }
}
