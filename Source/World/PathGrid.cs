using UnityEngine;

namespace LlamaCoop
{
    // Rescanning the whole farm stalls a frame. Most edits only cover a few squares.
    static class PathGrid
    {
        static Astar grid;

        static bool Solid(GameObject go)
        {
            foreach(var shape in go.GetComponentsInChildren<Collider2D>())
                if(shape.enabled && !shape.isTrigger)return true;
            return false;
        }

        static void Update(Bounds area)
        {
            if(!grid)grid=UnityEngine.Object.FindFirstObjectByType<Astar>();
            if(grid && AstarPath.active)grid.RescanAstarGraph(area);
        }

        internal static void Added(GameObject go)
        {
            CharacterManager.NoteLayoutChange(go);
            if(Solid(go))Update(BuildingController.Footprint(go));
        }

        internal static void Hide(GameObject go)
        {
            CharacterManager.NoteLayoutChange(go);
            bool solid=Solid(go);
            var area=BuildingController.Footprint(go);
            go.SetActive(false);
            if(solid)Update(area);
        }

        internal static void Remove(GameObject go)
        {
            Hide(go);
            UnityEngine.Object.Destroy(go);
        }

        internal static void Move(GameObject go,Vector2 position)
        {
            var from=BuildingController.Footprint(go);
            go.transform.position=position;
            Physics2D.SyncTransforms();
            Update(from);
            Added(go);
        }
    }
}
