using System;
using System.Linq;
using HarmonyLib;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // The game asks whether to go in. With others on the farm, also ask who with.
    [HarmonyPatch(typeof(SceneTransition),"EnterAsPlayer")]
    static class MazeEntrance
    {
        internal static bool asking;
        static void Prefix()=>asking=true;
        static void Finalizer()=>asking=false;
    }

    [HarmonyPatch(typeof(Confirmation),"initiateConfirmation",typeof(string),typeof(Action),typeof(Action),typeof(Action),
        typeof(bool),typeof(string),typeof(string),typeof(bool),typeof(bool),typeof(object))]
    static class MazeQuestion
    {
        static bool Prefix(string newQuestion,Action newConfirmFunction)
        {
            var s=Plugin.Current;
            if(!MazeEntrance.asking || s==null || !s.running || s.people.Count<2 || newQuestion!=Loc.Get("ui.confirm_enter_maze"))return true;
            s.plugin.ui.EnterMaze(s,newConfirmFunction);
            return false;
        }
    }

    internal sealed partial class CoopMenu
    {
        internal void EnterMaze(Session s,Action enter)
        {
            Begin("Maze Forest"+(s.bestFloor>0?"   |   Best: "+s.bestFloor:""),Hide);
            var inside=s.people.Values.Where(p=>p.area!=null && p.area.StartsWith("Forest#group.")).ToList();
            int floor=s.GroupFloor;
            string group=floor<0?"Start a group":"Join "+(inside.Count==0?"the group":inside.Count==1?inside[0].name:inside.Count+" others")+" on floor "+floor;
            Option(group,()=>Go(true));
            Option("Go alone",()=>Go(false));
            Option("Stay here",Hide);
            Show();
            void Go(bool together)
            {
                Hide();
                if(Plugin.Current!=s || !s.running)return;
                s.together=together;
                enter();
            }
        }
    }
}
