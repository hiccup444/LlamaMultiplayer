using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    sealed partial class GreenMap
    {
        readonly Dictionary<string,FarmerTag> pins=new Dictionary<string,FarmerTag>();
        readonly List<string> unused=new List<string>();
        readonly List<Rect> taken=new List<Rect>();
        RectTransform you;

        // Marks use the same message. Keep them beyond the edge of the town map.
        static readonly Vector2 offset=new Vector2(1000,0);
        [HarmonyPatch(typeof(Whereabouts),"Mark")]
        static class Mark
        {
            static void Prefix(ref Vector2 at)
            {
                if(showing && showing.Open)at+=offset;
            }
        }

        bool Position(string who,Member farmer,out Vector2 place)
        {
            place=default;
            int slot=Homes.Parse(farmer.area);
            if(slot>0)
            {
                place=Street.OnMap(Street.Door(slot));
                return true;
            }
            if(farmer.area!="MainScene" || farmer.watching)return false;
            Vector2 at;
            if(who==session.Me && session.hero)at=session.hero.transform.position;
            else at=farmer.MapPosition;
            place=Street.OnMap(at);
            return Street.Contains(at);
        }

        void Players()
        {
            if(!you)
            {
                var source=map.dragController.curLocationRt;
                you=Box(page,"You",Vector2.zero,new Vector2(21,21));
                var icon=you.gameObject.AddComponent<Image>();
                icon.sprite=source.GetComponent<Image>().sprite;
                icon.raycastTarget=false;
                var label=source.Find("YouLabel");
                if(label)Instantiate(label,you,false);
            }
            taken.Clear();
            void Reserve(TextMeshProUGUI label)
            {
                var board=(RectTransform)label.transform.parent;
                taken.Add(new Rect(board.anchoredPosition-board.sizeDelta*.5f,board.sizeDelta));
            }
            foreach(var cottage in cottages)Reserve(cottage);
            Reserve(back);
            Reserve(farm);
            Reserve(water);
            Vector2 self=default;
            bool here=session.people.TryGetValue(session.Me,out var me) && Position(session.Me,me,out self);
            you.gameObject.SetActive(here);
            if(here)
            {
                you.anchoredPosition=self;
                taken.Add(new Rect(self-Vector2.one*11,Vector2.one*22));
            }
            unused.Clear();
            unused.AddRange(pins.Keys);
            foreach(var row in session.people)
            {
                string id=row.Key;
                if(id!=session.Me && Position(id,row.Value,out var place))
                    Put(id,place,row.Value.name,row.Value);
                if(session.whereabouts.marks.TryGetValue(id,out var mark) && mark.until>session.Now && mark.at.x>500)
                    Put("mark "+id,mark.at-offset,"! "+row.Value.name+" !");
            }
            foreach(string id in unused)
            {
                Destroy(pins[id].tag.gameObject);
                pins.Remove(id);
            }
        }

        void Put(string id,Vector2 at,string name,Member farmer=null)
        {
            unused.Remove(id);
            if(!pins.TryGetValue(id,out var pin))
                pins[id]=pin=new FarmerTag(session,page,map,id);
            pin.Show(session,id,name,farmer);
            var target=farmer==null?at+Vector2.up*(6+pin.tag.sizeDelta.y/2):at;
            var box=Space(taken,target,pin.tag.sizeDelta);
            taken.Add(box);
            pin.Place(box,at);
        }

        static readonly Rect bounds=new Rect(-224,-142,448,268);
        internal static Rect Space(List<Rect> used,Vector2 at,Vector2 size) =>
            MapLabels.Place(used,bounds,at,size,2);
    }
}
