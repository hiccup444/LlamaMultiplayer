using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LlamaCoop
{
    // Movement only goes to people in the same area. The map needs a rough position for everyone else.
    internal sealed class Whereabouts
    {
        const float between=2; // seconds
        internal const float markTime=20; // seconds
        readonly Session session;
        readonly Dictionary<string,float> sent=new Dictionary<string,float>();
        internal readonly Dictionary<string,(Vector2 at,float until)> marks=new Dictionary<string,(Vector2,float)>();
        float nextMark;

        internal Whereabouts(Session session){this.session=session;}

        internal void Forget(string who)
        {
            sent.Remove(who);
            marks.Remove(who);
        }

        static bool Outdoors(string area) => area=="MainScene" || area=="CascadeForest";

        internal void Moved(string who,Parcel m)
        {
            if(!Outdoors(m.area) || session.people.Count<2 || sent.TryGetValue(who,out var next) && session.Now<next)return;
            sent[who]=session.Now+between;
            var spot=new Parcel{op="spot",key=who,area=m.area,x=m.x,y=m.y};
            foreach(var pair in session.people)
                if(pair.Key!=session.Me && pair.Key!=who && pair.Value.area!=m.area)session.Send(pair.Key,spot,false);
        }

        [FromHost("spot")]
        void Spot(Parcel m)
        {
            if(m.key==null || m.area==session.area || !session.people.TryGetValue(m.key,out var farmer) || farmer.area!=m.area)return;
            bool street=farmer.OnGreen;
            farmer.spot=new Vector2(m.x,m.y);
            if(street!=farmer.OnGreen)session.rosterVersion++;
        }

        internal void Mark(Vector2 at)
        {
            if(session.Now<nextMark)return;
            nextMark=session.Now+1;
            session.AskHost(new Parcel{op="mark",x=at.x,y=at.y});
        }

        [FromGuest("mark")]
        void RelayMark(string from,Parcel m)
        {
            if(!(Mathf.Abs(m.x)<2000 && Mathf.Abs(m.y)<2000) || !session.people.ContainsKey(from))return;
            var mark=new Parcel{op="marked",key=from,x=m.x,y=m.y};
            session.Broadcast(mark);
            Marked(mark);
        }

        [FromHost("marked")]
        void Marked(Parcel m)
        {
            if(m.key==null || !session.people.TryGetValue(m.key,out var farmer))return;
            marks[m.key]=(new Vector2(m.x,m.y),session.Now+markTime);
            if(m.key!=session.Me && !session.Watching)session.plugin.Note(farmer.name+" marked a spot on the map.");
        }
    }

    [HarmonyPatch(typeof(MapController),"LateUpdate")]
    static class MapPins
    {
        static readonly Dictionary<string,FarmerTag> pins=new Dictionary<string,FarmerTag>();
        static readonly List<string> old=new List<string>();
        static readonly List<Rect> taken=new List<Rect>();
        static readonly List<MapAreaClick> signs=new List<MapAreaClick>();
        static MapController shown;
        static bool street;
        static Rect view;
        static float next,scale=1;

        static void Postfix(MapController __instance)
        {
            var s=Plugin.Current;
            var drag=__instance.dragController;
            if(s==null || !s.running || !drag || !drag.curLocationRt)
            {
                Clear();
                return;
            }
            if(shown!=__instance)
            {
                Clear();
                shown=__instance;
            }
            var you=drag.curLocationRt;
            var space=(RectTransform)you.parent;
            // Zooming scales the whole map. Keep the names readable.
            float canvas=drag.canvas?drag.canvas.transform.lossyScale.x:1;
            float size=canvas/Mathf.Max(.0001f,space.lossyScale.x);
            if(size!=scale)
            {
                scale=size;
                next=0;
            }
            var mouse=Mouse.current;
            if(mouse?.rightButton.wasPressedThisFrame==true)Point(s,drag,space,mouse.position.ReadValue());
            bool green=shown.TryGetComponent(out GreenMap book) && book.Open;
            if(street!=green)
            {
                street=green;
                foreach(var pin in pins.Values)
                    if(pin.tag)pin.tag.gameObject.SetActive(!green);
                next=0;
            }
            if(green)return;
            if(Time.unscaledTime>=next)
            {
                next=Time.unscaledTime+.25f;
                Place(s,you,space);
            }
        }

        static void Point(Session s,Drag drag,RectTransform space,Vector2 mouse)
        {
            var camera=drag.canvas && drag.canvas.renderMode!=RenderMode.ScreenSpaceOverlay?drag.canvas.worldCamera:null;
            if(OnMap(drag,mouse) && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)drag.transform.parent,mouse,camera) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(space,mouse,camera,out var at))
                s.whereabouts.Mark(at);
        }

        static readonly List<RaycastResult> hits=new List<RaycastResult>();

        // Not a preview or a list lying over it.
        static bool OnMap(Drag drag,Vector2 mouse)
        {
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=mouse},hits);
            return hits.Count>0 && hits[0].gameObject.transform.IsChildOf(drag.transform);
        }

        static void Place(Session s,RectTransform you,RectTransform space)
        {
            taken.Clear();
            old.Clear();
            old.AddRange(pins.Keys);
            var here=you.GetComponent<CurLocation>();
            var window=(RectTransform)shown.dragController.transform.parent;
            Vector2 origin=you.localPosition-(Vector3)you.anchoredPosition;
            Vector2 Corner(Vector2 p)=>(Vector2)space.InverseTransformPoint(window.TransformPoint(p))-origin;
            var start=Corner(window.rect.min);
            view=new Rect(start,Corner(window.rect.max)-start);
            view.yMax-=21*scale;
            taken.Add(new Rect(you.anchoredPosition-Vector2.one*12,Vector2.one*24));
            shown.GetComponentsInChildren(false,signs);
            foreach(var sign in signs)
            {
                if(sign.name=="Farmer")continue;
                var rect=(RectTransform)sign.transform;
                var min=CornerFromSign(rect.rect.min);
                taken.Add(new Rect(min,CornerFromSign(rect.rect.max)-min));
                Vector2 CornerFromSign(Vector2 p)=>(Vector2)space.InverseTransformPoint(rect.TransformPoint(p))-origin;
            }
            foreach(var pair in s.people)
            {
                if(pair.Key!=s.Me && pair.Value.area!=null)
                {
                    var pin=Get(s,pair.Key,you,space);
                    if(Find(s,pair.Value,here,out var at))pin.at=at;
                    // Minigames aren't on the map, so they stay where they were last seen.
                    bool known=pin.at.HasValue;
                    if(pin.tag.gameObject.activeSelf!=known)pin.tag.gameObject.SetActive(known);
                    if(known)
                    {
                        var farmer=pair.Value;
                        string label=farmer.name;
                        if((farmer.area!="MainScene" || farmer.OnGreen) && Farmers.Activity(farmer)==null)
                            label+="\n"+Language.Say(Farmers.Status(farmer));
                        pin.Show(s,pair.Key,label,farmer);
                        Put(pin,pin.at.Value);
                    }
                    old.Remove(pair.Key);
                }
                if(s.whereabouts.marks.TryGetValue(pair.Key,out var mark) && s.Now<mark.until && mark.at.x<=500)
                {
                    string key="mark "+pair.Key;
                    var pin=Get(s,key,you,space);
                    pin.Show(s,key,"! "+pair.Value.name+" !");
                    Put(pin,mark.at-origin,true);
                    old.Remove(key);
                }
            }
            foreach(string key in old)
            {
                if(pins[key].tag)Object.Destroy(pins[key].tag.gameObject);
                pins.Remove(key);
            }
        }

        static bool Find(Session s,Member farmer,CurLocation here,out Vector2 at)
        {
            at=default;
            if(Homes.Parse(farmer.area)>0)
            {
                at=here.GetPosition(Street.FarmTurn);
                return true;
            }
            string area=farmer.area=="GeeseMiniGame"?"Forest":farmer.area;
            if(area=="MainScene" || area=="CascadeForest")
            {
                if(!farmer.Positioned && !farmer.spot.HasValue)return false;
                var pos=farmer.MapPosition;
                // The same numbers the game uses for your own marker.
                at=area=="MainScene"?here.GetPosition(pos):new Vector2(-220+pos.x/4,-15+pos.y);
                return true;
            }
            if(CurLocation.TryRegionMapPosition(area,out at))return true;
            if(!CurLocation.TryMainSceneDoor(area,here.cameraBoundaryList,s.Townsfolk,out var door))return false;
            at=here.GetPosition(door);
            return true;
        }

        static FarmerTag Get(Session s,string key,RectTransform you,RectTransform space)
        {
            if(!pins.TryGetValue(key,out var pin) || !pin.tag)
            {
                pins[key]=pin=new FarmerTag(s,space,shown,key);
                pin.tag.anchorMin=you.anchorMin;
                pin.tag.anchorMax=you.anchorMax;
            }
            pin.tag.localScale=new Vector3(scale,scale,1);
            return pin;
        }

        // People at the same door would cover each other's names.
        static void Put(FarmerTag pin,Vector2 at,bool mark=false)
        {
            var size=pin.tag.sizeDelta*scale;
            var target=at+Vector2.up*((mark?6:14)*scale+size.y/2);
            var place=view.Contains(at)?MapLabels.Place(taken,view,target,size,scale):new Rect(target-size/2,size);
            taken.Add(place);
            pin.Place(place,at);
        }

        static void Clear()
        {
            signs.Clear();
            if(pins.Count==0)return;
            foreach(var pin in pins.Values)
                if(pin.tag)Object.Destroy(pin.tag.gameObject);
            pins.Clear();
            next=0;
        }
    }

    internal sealed partial class CoopMenu
    {
        internal RectTransform MapTag(RectTransform map,out TextMeshProUGUI text)
        {
            var tag=Box(map,"Farmer",80,24);
            ImageAt(tag,null).color=new Color32(44,84,140,235);
            text=Caption(tag,"",9);
            text.enableAutoSizing=false;
            text.textWrappingMode=TextWrappingModes.NoWrap;
            text.overflowMode=TextOverflowModes.Ellipsis;
            text.lineSpacing=-25;
            text.color=Color.white;
            return tag;
        }
    }
}
