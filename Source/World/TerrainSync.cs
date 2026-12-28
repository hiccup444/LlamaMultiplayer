using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(SpecialTilePlacementController),"PlaceObject")]
    static class TerrainSync
    {
        static AccessTools.FieldRef<SpecialTilePlacementController,T> Field<T>(string name)
            => AccessTools.FieldRefAccess<SpecialTilePlacementController,T>(name);
        static readonly AccessTools.FieldRef<SpecialTilePlacementController,Tilemap> grass=Field<Tilemap>("grassTileMap"),
            paths=Field<Tilemap>("bottomPlacedTileMap"),selected=Field<Tilemap>("selectedTileMap");
        static readonly AccessTools.FieldRef<SpecialTilePlacementController,TileBase> seed=Field<TileBase>("grassTile"),
            preview=Field<TileBase>("prevTile");
        static readonly AccessTools.FieldRef<SpecialTilePlacementController,Vector3Int> aim=Field<Vector3Int>("prevTilePos");
        static readonly System.Reflection.MethodInfo clear=AccessTools.Method(typeof(SpecialTilePlacementController),"ClearAim");

        static void Postfix()
        {
            var s=Plugin.Current;
            if(s==null)return;
            s.Touch(Native.cutGrass);
            s.Touch(Native.grass);
            s.Touch(Native.paths);
        }

        static SpecialTilePlacementController Controller() =>
            Plugin.Current?.area=="MainScene" && !SceneTransition.transitionInProgress?
                Native.Find<SpecialTilePlacementController>():null;

        static void Set(SpecialTilePlacementController c,Tilemap map,Vector2 position,TileBase tile)
        {
            var cell=SpecialTilePlacementController.ToTilemapPos(position);
            // The preview borrows the real tile until the cursor moves.
            if(preview(c) && selected(c)==map && SpecialTilePlacementController.ToTilemapPos(aim(c))==cell)
                clear.Invoke(c,null);
            map.SetTile(cell,tile);
        }

        internal static void Grass(VectorList list,string json,bool added)
        {
            var c=Controller();
            var old=c?new HashSet<Vector2>(list.vectors):null;
            JsonUtility.FromJsonOverwrite(json,list);
            if(!c || !grass(c))return;
            foreach(var p in list.vectors)
                if(!old.Remove(p))Set(c,grass(c),p,added?seed(c):null);
            foreach(var p in old)Set(c,grass(c),p,added?null:seed(c));
        }

        internal static void Paths(PlacedItems state,string json,Inventory bag)
        {
            var c=Controller();
            var old=new Dictionary<Vector2,string>();
            if(c)
                foreach(var item in state.GetPlacedItems("MainScene"))old[item.itemPosition]=item.itemId;
            JsonUtility.FromJsonOverwrite(json,state);
            if(!c || !paths(c))return;
            foreach(var item in state.GetPlacedItems("MainScene"))
            {
                var pos=item.itemPosition;
                if((!old.TryGetValue(pos,out string id) || id!=item.itemId) &&
                    bag.itemDictionaryx.TryGet(item.itemId) is TileItem path)
                    Set(c,paths(c),pos,path.GetTile());
                old.Remove(pos);
            }
            foreach(var pos in old.Keys)Set(c,paths(c),pos,null);
        }
    }
}
