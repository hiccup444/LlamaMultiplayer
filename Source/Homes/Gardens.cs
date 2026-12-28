using HarmonyLib;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(PlacementController),"BlueprintIsWithinFarmArea")]
    static class Gardens
    {
        static void Postfix(PlacementController __instance,SpriteRenderer ___placeableObjectBlueprintSpriteRenderer,ref bool __result)
        {
            if(__result || !Street.Ready || __instance is BuildingPlacementController || __instance is PondPlacementController)return;
            var box=___placeableObjectBlueprintSpriteRenderer.bounds;
            if(!Street.Contains(box.center))return;
            bool solid=!(__instance is TilePlacementController tiles) || tile(tiles).isCollidable;
            // Check the whole footprint, including the middle of a long fence.
            int xSteps=Mathf.CeilToInt(box.size.x*2),ySteps=Mathf.CeilToInt(box.size.y*2);
            for(int x=0;x<=xSteps;x++)
                for(int y=0;y<=ySteps;y++)
                    if(!Street.Buildable(new Vector2(Mathf.Min(box.max.x,box.min.x+x*.5f),
                        Mathf.Min(box.max.y,box.min.y+y*.5f)),solid))return;
            __result=true;
        }
        static readonly AccessTools.FieldRef<TilePlacementController,TileItem> tile=
            AccessTools.FieldRefAccess<TilePlacementController,TileItem>("itemBeingPlaced");
    }

    [HarmonyPatch(typeof(SpecialTilePlacementController),"PlaceTileTemporarily")]
    static class GardenPaths
    {
        // The game uses the preview tile to decide whether it can place a path.
        static bool Prefix(SpecialTilePlacementController __instance,Tilemap ___selectedTileMap,Vector3Int pos)
        {
            if(!Street.Ready || !Street.Contains(__instance.player.transform.position))return true;
            var cell=SpecialTilePlacementController.ToTilemapPos(pos);
            return Street.Buildable(___selectedTileMap.GetCellCenterWorld(cell),false);
        }
    }
}
