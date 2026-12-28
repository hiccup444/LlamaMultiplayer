using System;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    static class Homes
    {
        internal const int Count=7;
        const int first=2000; // 1000 and 1001 belong to the original house and barn
        internal static int Id(int slot)=>slot==0?1000:first+slot;
        internal static int Slot(PlacedBuilding b)=>b!=null && b.type==PlacedBuilding.Type.PlayerHouse &&
            b.buildingId>first && b.buildingId<=first+Count?b.buildingId-first:0;
        internal static string Room(int slot)=>slot==0?"PlayerHouse":"PlayerHouse#"+slot;
        internal static int Parse(string room)
        {
            if(room=="PlayerHouse")return 0;
            if(room==null || room.Length!=13 || !room.StartsWith("PlayerHouse#",StringComparison.Ordinal))return -1;
            int n=room[12]-'0';
            return n>=1 && n<=Count?n:-1;
        }

        internal static PlacedBuildings All=>(PlacedBuildings)Plugin.Current.native.game.objects[Native.buildings];
        internal static int Inside
        {
            get
            {
                if(Plugin.Current?.started!=true || SceneController.ActiveSceneName()!="PlayerHouse")return -1;
                int entry=All.GetBuildingEnteredIdx();
                return entry>first && entry<=first+Count?entry-first:Slot(All.GetBuildingEntered());
            }
        }

        internal static int Own
        {
            get
            {
                var s=Plugin.Current;
                if(s?.homes!=null)
                    for(int i=1;i<s.homes.Length;i++)if(s.homes[i]?.owner==s.Me)return i;
                return 0;
            }
        }

        internal static int Mine
        {
            get
            {
                var s=Plugin.Current;
                if(s?.homes!=null)
                    for(int i=0;i<s.homes.Length;i++)if(s.homes[i]?.partner==s.Me)return i;
                return Own;
            }
        }

        internal static bool Settled=>Plugin.Current is Session s &&
            (s.Hosting || Mine>0 || s.homes?[0]?.partner==s.Me);

        internal static int Spouse(int npc)
        {
            var houses=Plugin.Current?.homes;
            if(npc>=0 && houses!=null)
                for(int i=0;i<houses.Length;i++)if(houses[i]?.spouse==npc)return i;
            return -1;
        }

        internal static int Level(int slot)=>slot<0 || Plugin.Current==null?-1:All.GetBuilding(Id(slot))?.upgrade??-1;
        internal static string Name(int slot)=>Plugin.Current?.homes?[slot]?.name;
        internal static string Title(int slot)=>Name(slot) is string name?name+"'s house":"Cottage "+slot;

        internal static string Sign(int slot)=>Name(slot)==null?"Cottage "+slot+" (vacant)":Title(slot);

        internal static bool HasVacancy
        {
            get
            {
                var homes=Plugin.Current?.homes;
                if(homes!=null)
                    for(int i=1;i<homes.Length;i++)if(homes[i]==null)return true;
                return false;
            }
        }

        internal static void Enter(int slot)
        {
            var s=Plugin.Current;
            if(s?.running!=true || s.area!="MainScene" || SceneTransition.transitionInProgress ||
                s.plugin.ui.open || s.Watching || s.Busy || slot<1 || slot>Count)return;
            if(!Settled && Name(slot)==null)s.plugin.ui.Cottage(s,slot);
            else Visit(slot);
        }

        internal static void Visit(int slot)
        {
            var scene=SceneLookup.One<SceneController>();
            if(!scene || SceneTransition.transitionInProgress || Plugin.Current?.area!="MainScene")return;
            scene.sceneTransition.PlayerTransition(scene.homeSceneInfo);
            if(SceneTransition.transitionInProgress)Arrive(slot);
        }

        internal static void Arrive(int slot)
        {
            All.SetBuildingEnteredIdx(Id(slot));
            var outside=(SceneInfo)Plugin.Current.native.game.objects[Native.outside];
            outside.entrance=Street.Door(slot);
        }
    }

    internal sealed partial class CoopMenu
    {
        internal void Cottage(Session s,int slot)
        {
            Begin(Homes.Title(slot));
            Option("Make this my home",()=>{Hide();s.ClaimHome(slot);});
            Option("Visit",()=>{Hide();Homes.Visit(slot);});
            Option("Back",Hide);
            Show();
        }
    }
}
