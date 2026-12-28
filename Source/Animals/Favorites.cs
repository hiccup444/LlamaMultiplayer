using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Favorites belong to the farm. The game only redraws the stars for whoever clicked one.
    static class Favorites
    {
        static readonly System.Reflection.MethodInfo drawButton=AccessTools.Method(typeof(AnimalInformation),"UpdateFavoriteButton");
        static readonly HashSet<int> known=new HashSet<int>();

        internal static void Check(Animals herd)
        {
            var now=herd.animalDict.Values.Where(a=>a.Favorite).Select(a=>a.id);
            if(known.SetEquals(now))return;
            known.Clear();
            known.UnionWith(now);
            foreach(var tile in Object.FindObjectsByType<ItemDetails>(FindObjectsSortMode.None))
                if(tile.selectedAnimal!=null)ListCreator.RefreshFavoriteStar(tile);
            var card=Object.FindFirstObjectByType<AnimalInformation>();
            if(card && card.isActiveAndEnabled && card.animalTraitInformation!=null)drawButton.Invoke(card,new object[]{card.animalTraitInformation});
        }
    }
}
