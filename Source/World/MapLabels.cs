using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    static class MapLabels
    {
        // Try above and below the crowd first, then either side.
        internal static Rect Place(List<Rect> used,Rect view,Vector2 at,Vector2 size,float gap)
        {
            float x=Mathf.Clamp(at.x-size.x/2,view.xMin,view.xMax-size.x);
            float y=Mathf.Clamp(at.y-size.y/2,view.yMin,view.yMax-size.y);
            var best=new Rect(x,y,size.x,size.y);
            float distance=float.MaxValue;
            void Try(float left,bool up)
            {
                if(left<view.xMin || left+size.x>view.xMax)return;
                var box=new Rect(left,y,size.x,size.y);
                for(int i=0;i<used.Count;i++)
                {
                    if(!box.Overlaps(used[i]))continue;
                    box.y=up?used[i].yMax+gap:used[i].yMin-gap-size.y;
                    if(box.yMin<view.yMin || box.yMax>view.yMax)return;
                    i=-1;
                }
                float apart=(box.center-at).sqrMagnitude;
                if(apart>=distance)return;
                best=box;
                distance=apart;
            }
            Try(x,true);
            if(distance<float.MaxValue && best.y==y)return best;
            Try(x,false);
            foreach(var other in used)
            {
                float left=other.xMin-gap-size.x,right=other.xMax+gap;
                Try(left,true);
                Try(left,false);
                Try(right,true);
                Try(right,false);
            }
            return best;
        }
    }
}
