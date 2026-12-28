using TMPro;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal int GroupStars => area!=null && stars.TryGetValue(area,out var found)?found.Count:0;
        internal int Needed => (level+1)*2;

        internal Parcel MazeAction(string action,string floor,Vector2 spot,int index=0)
        {
            Vector2 here=hero.transform.position;
            return new Parcel{op=action,area=floor,count=index,x=spot.x,y=spot.y,cx=here.x,cy=here.y};
        }

        // The pickup can beat the last movement packet to the host.
        internal static bool InReach(Parcel m,float distance)
        {
            float dx=m.x-m.cx,dy=m.y-m.cy;
            return dx*dx+dy*dy<=distance*distance;
        }
    }

    internal sealed partial class CoopMenu
    {
        RectTransform groupHud;
        TextMeshProUGUI progress;
        int shownCount,shownGoal,shownParty;

        void MazeProgress(Session s)
        {
            if(s==null || !s.InParty || !s.hero)
            {
                if(groupHud)Object.Destroy(groupHud.gameObject);
                return;
            }
            if(s.Descending && !Typing && !WritingElsewhere() && Plugin.Pressed(plugin.holdOn.Value))s.HoldOn();
            bool show=s.FreeToMove();
            if(groupHud && groupHud.gameObject.activeSelf!=show)groupHud.gameObject.SetActive(show);
            if(!show)return;
            if(!groupHud)
            {
                groupHud=Canvas("Group stars");
                var panel=Box(groupHud,"Progress",310,48);
                panel.anchoredPosition=new Vector2(-80,view.y/2-42);
                var bg=ImageAt(panel,board);
                bg.raycastTarget=false;
                bg.color=new Color32(255,225,187,255);
                progress=Caption(panel,"",22);
                progress.color=new Color32(102,49,56,255);
                shownCount=-1;
            }
            if(s.Descending)
            {
                string leaving=Language.Say("Next floor in "+s.DescendIn+" s");
                if(progress.text!=leaving)progress.text=leaving;
                shownCount=-1;
                return;
            }
            int count=s.GroupStars,goal=s.Needed,party=0;
            foreach(var player in s.people.Values)if(player.area==s.area && !player.watching)party++;
            if(count==shownCount && goal==shownGoal && party==shownParty)return;
            shownCount=count;shownGoal=goal;shownParty=party;
            progress.text=Language.Say((count>=goal?"Statue ready":"Stars "+count+" / "+goal)+"   |   "+party+" on this floor");
        }
    }
}
