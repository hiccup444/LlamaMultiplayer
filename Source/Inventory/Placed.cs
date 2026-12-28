using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal static class Placed
    {
        static readonly System.Reflection.MethodInfo decor=AccessTools.Method(typeof(ItemPlacementController),"CreatePlacedGO");
        static readonly System.Reflection.MethodInfo fixture=AccessTools.Method(typeof(PrefabPlacementController),"CreatePlacedObject");

        static (string,string,Vector2,Direction,string) Key(PlacedItem p) =>
            (p.itemId,p.itemInstanceId,p.itemPosition,p.direction,p.metadata);

        internal static void Apply(PlacedItems state,string json,Inventory bag,bool complex)
        {
            var area=Plugin.Current?.area;
            if(area==null || SceneTransition.transitionInProgress)
            {
                JsonUtility.FromJsonOverwrite(json,state);
                return;
            }

            // Pickup removes the actual PlacedItem by reference. Keep every unchanged one.
            var old=state.GetPlacedItems(area).GroupBy(Key).ToDictionary(g=>g.Key,g=>new Queue<PlacedItem>(g));
            // Unity would load the new list into the old pieces, whatever order they're in.
            state.sceneToPlacedItems=new PlacedItems.SceneToPlacedItems();
            JsonUtility.FromJsonOverwrite(json,state);
            var list=state.GetPlacedItems(area);
            var added=new List<PlacedItem>();
            for(int i=0;i<list.Count;i++)
            {
                if(old.TryGetValue(Key(list[i]),out var matches) && matches.Count>0)list[i]=matches.Dequeue();
                else added.Add(list[i]);
            }
            var removed=new HashSet<PlacedItem>(old.Values.SelectMany(q=>q));
            if(removed.Count>0)
            {
                if(complex)
                {
                    foreach(var pot in UnityEngine.Object.FindObjectsByType<PlantBox>(FindObjectsSortMode.None))
                        if(removed.Contains(pot.placedItem))Remove(pot.gameObject);
                    foreach(var tree in UnityEngine.Object.FindObjectsByType<CustomTree>(FindObjectsSortMode.None))
                        if(removed.Contains(tree.placedItem))Remove(tree.gameObject);
                    foreach(var pick in UnityEngine.Object.FindObjectsByType<PickableGO>(FindObjectsSortMode.None))
                        if(removed.Contains(pick.placedItem))Remove(pick.gameObject);
                }
                foreach(var obj in UnityEngine.Object.FindObjectsByType<global::Object>(FindObjectsSortMode.None))
                    if(!obj.natural && removed.Contains(obj.placedItem))Remove(obj.gameObject);
            }
            if(added.Count==0)return;
            var simple=complex?null:Native.Find<ItemPlacementController>();
            var prefabs=complex?Native.Find<PrefabPlacementController>():null;
            foreach(var piece in added)
            {
                var item=bag.itemDictionaryx.TryGet(piece.itemId);
                if(!item)continue;
                if(simple && decor!=null)decor.Invoke(simple,new object[]{item,piece});
                if(!prefabs || fixture==null)continue;
                var prefab=prefabs.PrefabFor(item.prefabType);
                if(!prefab)continue;
                var go=(GameObject)fixture.Invoke(prefabs,new object[]{item,prefab,piece.itemPosition,
                    item.DirectionToSprite(piece.direction),piece.itemInstanceId,piece,true});
                CharacterManager.NoteLayoutChange(go);
            }
        }

        static void Remove(GameObject go)
        {
            // Without the chair there's no way to stand up again.
            foreach(var chair in go.GetComponentsInChildren<Chair>())if(chair.isSitting)chair.GetUp();
            PathGrid.Remove(go);
        }

        // Two identical chairs share a blueprint, but each has its own id.
        [HarmonyPatch(typeof(PrefabPlacementController),"PlaceObject")]
        static class HeldPiece
        {
            static bool Prefix(PrefabPlacementController __instance,Inventory ___playerInventory,Item ___itemBeingPlaced,ref string ___itemInstanceId)
            {
                if(Plugin.Current?.running!=true || string.IsNullOrEmpty(___itemInstanceId))return true;
                var bag=___playerInventory;
                var id=bag.currentitemInstanceId;
                if(bag.currentItem==___itemBeingPlaced && !string.IsNullOrEmpty(id) && bag.CountOf(bag.currentItem,id)>0)
                {
                    ___itemInstanceId=id;
                    return true;
                }
                __instance.EndPlacement();
                return false;
            }
        }

        // Two people can fell the same tree. Leave the wood until the host picks whose it is.
        [HarmonyPatch(typeof(global::Object),"Pickup")]
        static class Unconfirmed
        {
            static bool Prefix(global::Object __instance)
            {
                var s=Plugin.Current;
                return s==null || !s.running || __instance.placedItem==null ||
                    !s.Unconfirmed(Native.fixtures) && !s.Unconfirmed(Native.decor);
            }
        }
    }

    // Each copy rolls its own trees. Saved trees share a list with furniture.
    [HarmonyPatch(typeof(SpawnObject),"generateTree")]
    static class FarmTrees
    {
        static bool Prefix(bool save)
        {
            if(!save || SceneController.ActiveSceneType()!=Loader.Scene.MainScene)return true;
            var s=Plugin.Current;
            if(s==null)return true;
            if(s.running && s.simulation!=s.Me || !s.running && !s.Hosting)return false;
            s.Touch(Native.fixtures);
            s.Touch(Native.trees);
            return true;
        }
    }

    [HarmonyPatch(typeof(PlantBox),"OnPrimary")]
    static class Watering
    {
        static void Postfix() => Plugin.Current?.Touch(Native.boxes);
    }

    [HarmonyPatch(typeof(PlantSlotData),"Clear")]
    static class ClearSlot
    {
        static void Postfix() => Plugin.Current?.Touch(Native.boxes);
    }
}
