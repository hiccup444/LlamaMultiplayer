using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace LlamaCoop
{
    static class FloorTiles
    {
        static readonly System.Reflection.MethodInfo collision=AccessTools.Method(typeof(TilePlacementController),"SetCollisionTile");
        static readonly AccessTools.FieldRef<TilePlacementController,Tilemap> floor=
            AccessTools.FieldRefAccess<TilePlacementController,Tilemap>("placementTileMap");
        static readonly AccessTools.FieldRef<TilePlacementController,Tilemap> fence=
            AccessTools.FieldRefAccess<TilePlacementController,Tilemap>("placementTileMapCollision");

        static Dictionary<(Vector3Int,bool),TileItem> Tiles(List<PlacedItem> pieces,Inventory bag)
        {
            var result=new Dictionary<(Vector3Int,bool),TileItem>();
            foreach(var piece in pieces)
                if(bag.itemDictionaryx.TryGet(piece.itemId) is TileItem item && item.forTileMap==TileItem.ForTileMap.PlacedTiles)
                    result[(TilePlacementController.ToTilemapPos(piece.itemPosition),item.isCollidable)]=item;
            return result;
        }

        internal static void Apply(PlacedItems state,string json,Inventory bag)
        {
            var area=Plugin.Current?.area;
            var control=area==null || SceneTransition.transitionInProgress?null:Native.Find<TilePlacementController>();
            var old=control?Tiles(state.GetPlacedItems(area),bag):null;
            JsonUtility.FromJsonOverwrite(json,state);
            if(!control)return;
            var next=Tiles(state.GetPlacedItems(area),bag);
            foreach(var tile in old)
                if(!next.ContainsKey(tile.Key))Set(control,tile.Key,null);
            foreach(var tile in next)
                if(!old.TryGetValue(tile.Key,out var previous) || previous!=tile.Value)
                    Set(control,tile.Key,tile.Value.GetTile());
        }

        static void Set(TilePlacementController control,(Vector3Int cell,bool solid) key,TileBase tile)
        {
            if(!key.solid)
            {
                if(floor(control))floor(control).SetTile(key.cell,tile);
                return;
            }
            var map=fence(control);
            if(!map)return;
            // The game's fence helper also updates paths and the collider.
            if(SceneController.ActiveSceneType()==Loader.Scene.MainScene && collision!=null)
                collision.Invoke(control,new object[]{key.cell,tile});
            else map.SetTile(key.cell,tile);
        }
    }
}
