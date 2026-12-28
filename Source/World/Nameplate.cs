using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class Nameplate
    {
        const float aboveHead=2.13f, height=.48f;
        readonly Transform label;
        readonly float width;
        bool placed,below;
        float side;
        Vector2 speed;

        internal Nameplate(Transform parent,string name,float y=aboveHead)
        {
            var go=new GameObject("Label");
            go.transform.SetParent(parent,false);
            go.transform.localPosition=new Vector3(0,y,0);
            var text=go.AddComponent<TextMeshPro>();
            var ui=Plugin.Current?.plugin.ui;
            if(ui!=null && ui.font)text.font=ui.font;
            text.fontSize=3.15f;
            text.fontStyle=FontStyles.Bold;
            text.color=new Color32(91,44,52,255);
            text.alignment=TextAlignmentOptions.Center;
            // Draw the name above the scenery, even if the farmer is behind it.
            text.sortingLayerID=SortingLayer.NameToID("ForegroundTrees");
            text.sortingOrder=200;
            text.richText=false;
            text.text=name;
            width=text.preferredWidth+.32f;
            label=go.transform;
            if(ui==null || !ui.button)return;
            var panel=new GameObject("Nameplate").AddComponent<SpriteRenderer>();
            panel.transform.SetParent(go.transform,false);
            panel.sprite=ui.button;
            panel.sortingLayerID=text.sortingLayerID;
            panel.sortingOrder=text.sortingOrder-1;
            var size=panel.sprite.bounds.size;
            panel.transform.localScale=new Vector3(width/size.x,height/size.y,1);
        }

        internal static Rect Body(Vector3 feet)=>new Rect(feet.x-.48f,feet.y,.96f,1.82f);

        internal void Place(List<Rect> taken)
        {
            var feet=label.parent.position;
            var here=new Rect(feet.x-width/2,feet.y+aboveHead-height/2,width,height);
            Vector2 from=label.localPosition;
            var box=Spot(taken,here,from.x,below);
            // Reserve the spot now so the other names don't chase this one.
            taken.Add(box);
            Vector2 goal=box.center-(Vector2)feet;
            bool under=goal.y<0;
            if(placed && below!=under)
            {
                float nearest=Mathf.Abs(from.x)>.1f ? from.x : goal.x;
                side=Mathf.Sign(nearest)*(width/2+.58f);
            }
            below=under;
            if(placed)goal=Slide(from,goal);
            placed=true;
            if(from!=goal)label.localPosition=goal;
        }

        Vector2 Slide(Vector2 from,Vector2 goal)
        {
            // Go around the farmer instead of dragging their name across their face.
            if(Mathf.Abs(from.y-goal.y)<.18f)side=0;
            if(side!=0)
            {
                goal.x=side;
                if(Mathf.Abs(from.x-side)>.25f)goal.y=from.y;
            }
            if((goal-from).sqrMagnitude>.000004f)
                return Vector2.SmoothDamp(from,goal,ref speed,.09f,16,Time.unscaledDeltaTime);
            speed=Vector2.zero;
            return goal;
        }

        internal static Rect Spot(List<Rect> taken,Rect home,float lastX,bool under=false)
        {
            var best=Above(taken,home,.56f,out bool behind);
            if(!behind || best.y-home.y<.65f)return best;

            var feet=home;
            feet.y-=aboveHead+.36f;
            bool room=Above(taken,feet,.12f,out _).y==feet.y;
            if(under && room)return feet;

            // In a queue the next farmer can push our name all the way up the street.
            float cost=best.y-home.y;
            for(int i=-2;i<=2;i++)
            {
                var box=home;
                float offset=i*(home.width/2+.8f)/2;
                box.x+=offset;
                box=Above(taken,box,.2f,out _);
                float move=box.y-home.y+Mathf.Abs(offset)*.6f;
                if(offset*lastX<0)move+=.4f;
                if(move>=cost)continue;
                best=box;
                cost=move;
            }
            // In two crowded rows the front names would look like they belonged to the back row.
            return room && cost>.65f ? feet : best;
        }

        static Rect Above(List<Rect> taken,Rect box,float margin,out bool behind)
        {
            behind=false;
            for(int i=0;i<taken.Count;i++)
            {
                var space=taken[i];
                space.xMin-=margin;
                space.xMax+=margin;
                if(!box.Overlaps(space))continue;
                if(space.height>height)behind=true;
                box.y=space.yMax+.08f;
                i=-1;
            }
            return box;
        }
    }
}
