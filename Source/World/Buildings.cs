using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Newtonsoft.Json.Linq;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    static class Buildings
    {
        const string farmhouse="PlayerHouse",barnRoom="Barn#";
        const int houseEntered=1000; // from SceneController.GoHome

        // What the game calls the inside of a building.
        internal static string Room(PlacedBuilding b,int index) => b.type==PlacedBuilding.Type.PlayerHouse?
            Homes.Room(Homes.Slot(b)):SceneController.BuildBarnSceneName(index);

        // The buildingEnteredIdx for a room, or -1 if it isn't one of ours.
        internal static int Entered(string room)
        {
            if(room==farmhouse)return houseEntered;
            if(Homes.Parse(room)>0)return Homes.Id(Homes.Parse(room));
            return room!=null && room.StartsWith(barnRoom,System.StringComparison.Ordinal) && int.TryParse(room.Substring(barnRoom.Length),out int index)?index:-1;
        }

        // The game records where we stood just before walking through the door.
        internal static void MoveExits(Farm farm,string json)
        {
            var before=JsonUtility.FromJson<PlacedBuildings.Mutable>(farm.shared[Native.buildings]);
            var after=JsonUtility.FromJson<PlacedBuildings.Mutable>(json);
            for(int i=0;i<before.buildings.Count;i++)
            {
                var old=before.buildings[i];
                var next=after.buildings.Find(b=>b.buildingId==old.buildingId);
                if(next==null || old.itemPosition==next.itemPosition)continue;
                var delta=next.itemPosition-old.itemPosition;
                foreach(var f in farm.players.Values)
                {
                    if((string)JObject.Parse(f.personal[Native.player])["saveScene"]!=Room(old,i))continue;
                    var row=JObject.Parse(f.personal[Native.outside]);
                    var door=row["entrance"];
                    door["x"]=(float)door["x"]+delta.x;
                    door["y"]=(float)door["y"]+delta.y;
                    f.personal[Native.outside]=Native.Compact(row);
                }
            }
        }

        static readonly AccessTools.FieldRef<Barn,DescriptionSign> sign=AccessTools.FieldRefAccess<Barn,DescriptionSign>("sign");

        internal static void Apply(PlacedBuildings.Mutable state,string json,SceneInfo outside)
        {
            var incoming=JsonUtility.FromJson<PlacedBuildings.Mutable>(json);
            var controller=UnityEngine.Object.FindFirstObjectByType<BuildingController>();
            bool live=controller && controller.StartFinished && controller.buildingObjects!=null &&
                Plugin.Current?.area=="MainScene" && !SceneTransition.transitionInProgress;
            var build=new List<PlacedBuilding>();
            var gone=new List<PlacedBuilding>(state.buildings);
            var upgraded=new List<PlacedBuilding>();
            PlacedBuilding redrawn=null;
            // Barn doors, upgrade menus and exits keep these references.
            for(int i=0;i<incoming.buildings.Count;i++)
            {
                var next=incoming.buildings[i];
                int index=state.buildings.FindIndex(b=>b.buildingId==next.buildingId);
                if(index<0)
                {
                    if(live)Construction.MakeRoom(next.itemPosition);
                    build.Add(next);
                    continue;
                }
                var old=state.buildings[index];
                gone.Remove(old);
                incoming.buildings[i]=old;
                bool moved=old.itemPosition!=next.itemPosition,renamed=old.buildingName!=next.buildingName;
                bool rebuilt=old.status!=next.status || old.upgrade!=next.upgrade || old.buildingItemId!=next.buildingItemId ||
                    renamed && next.status==PlacedBuilding.Status.WaitingBuilt;
                if(moved && Plugin.Current?.area==Room(old,index))outside.entrance+=next.itemPosition-old.itemPosition;
                bool outsideTown=Homes.Slot(old)>0;
                if(live && !outsideTown && (moved || rebuilt))Construction.LetGo(old);
                if(live && moved)Construction.MakeRoom(next.itemPosition);
                var go=live?Standing(controller,old):null;
                if(live && !outsideTown && (rebuilt || moved && !go))
                {
                    Remove(controller,old,go);
                    build.Add(old);
                }
                else if(go && moved)PathGrid.Move(go,next.itemPosition);
                if(old.upgrade!=next.upgrade)
                {
                    upgraded.Add(old);
                    if(old.type==PlacedBuilding.Type.PlayerHouse)Plugin.Current?.RerouteFamily();
                }
                bool inside=Plugin.Current?.area==Room(old,index) && !SceneTransition.transitionInProgress;
                bool redraw=inside && (old.upgrade!=next.upgrade || old.flooringId!=next.flooringId || old.wallsId!=next.wallsId);
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(next),old);
                if(redraw)redrawn=old;
                if(inside && renamed)RoomLayout.Renamed(next.buildingName);
                if(go && renamed && !rebuilt && go.TryGetComponent<Barn>(out var barn) && sign(barn))
                    sign(barn).dialog=Loc.Format("ui.barn_sign",barn.DisplayName);
            }
            if(live)
                foreach(var old in gone)
                {
                    Construction.LetGo(old);
                    Remove(controller,old,Standing(controller,old));
                }
            state.buildings.Clear();
            state.buildings.AddRange(incoming.buildings);
            if(redrawn!=null)RoomLayout.Redraw(redrawn.upgrade);
            if(live && build.Count>0)Build(controller,state,build);
            foreach(var building in upgraded)Construction.Upgraded(building);
        }

        static GameObject Standing(BuildingController controller,PlacedBuilding building) =>
            controller.buildingObjects.Find(go=>go && (Vector2)go.transform.position==building.itemPosition);

        static void Remove(BuildingController controller,PlacedBuilding building,GameObject go)
        {
            controller.buildingsUnderConstruction.RemoveAll(work=>work.buildingId==building.buildingId);
            controller.buildingObjects.RemoveAll(x=>!x || x==go);
            if(go)PathGrid.Remove(go);
        }

        // The game only knows how to load every building, so show it a shorter list.
        static void Build(BuildingController controller,PlacedBuildings.Mutable state,List<PlacedBuilding> build)
        {
            var all=state.buildings;
            var standing=controller.buildingObjects;
            state.buildings=build;
            controller.buildingObjects=new List<GameObject>();
            try {controller.LoadSavedPlacedBuildings();}
            finally
            {
                state.buildings=all;
                standing.AddRange(controller.buildingObjects);
                var added=controller.buildingObjects;
                controller.buildingObjects=standing;
                Physics2D.SyncTransforms();
                foreach(var go in added)if(go)PathGrid.Added(go);
            }
        }
    }
}
