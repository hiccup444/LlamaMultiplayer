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

        // Everyone comes through the same door.
        internal void Place(List<Rect> taken)
        {
            var feet=label.parent.position;
            float bottom=feet.y+aboveHead-height/2;
            var box=new Rect(feet.x-width/2,bottom,width,height);
            for(int i=0;i<taken.Count;i++)
            {
                if(!box.Overlaps(taken[i]))continue;
                box.y=taken[i].yMax+.08f;
                i=-1;
            }
            taken.Add(box);
            float y=aboveHead+(box.y-bottom);
            if(!Mathf.Approximately(label.localPosition.y,y))label.localPosition=new Vector3(0,y,0);
        }
    }
}
