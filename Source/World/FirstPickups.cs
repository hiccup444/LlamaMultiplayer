using System.Collections.Generic;

namespace LlamaCoop
{
    // The game keeps this flag on the item, even after going back to the title.
    internal sealed class FirstPickups
    {
        readonly HashSet<string> track = new HashSet<string>();
        readonly List<(Item item, bool seen)> solo = new List<(Item, bool)>();

        internal void AtTitle(AccountListCreator menu)
        {
            if (track.Count != 0) return;
            var manager = menu.gameSaveManager ? menu.gameSaveManager.GetComponent<GameSaveManager>() : Native.Find<GameSaveManager>();
            if (manager && manager.objects.Count > Native.bag && manager.objects[Native.bag] is Inventory bag)
                Remember(bag.itemDictionaryx);
        }

        void Remember(ItemDictionary items)
        {
            // Some items already count as seen on a brand new farm.
            if (!items || items.itemArray == null || track.Count != 0) return;
            foreach (var item in items.itemArray)
                if (item && !item.pickedUpAtLeastOnce) track.Add(item.Id);
        }

        internal void Enter(Native farm)
        {
            var items = farm.Bag.itemDictionaryx;
            Remember(items);
            if (!items || items.itemArray == null || solo.Count != 0) return;
            var collected = farm.Person.totalCollected;
            foreach (var item in items.itemArray)
            {
                if (!item || !track.Contains(item.Id)) continue;
                solo.Add((item, item.pickedUpAtLeastOnce));
                item.pickedUpAtLeastOnce = collected?.Contains(item.Id) == true;
            }
        }

        internal void Leave()
        {
            foreach (var (item, seen) in solo)
                if (item) item.pickedUpAtLeastOnce = seen;
            solo.Clear();
        }
    }
}
