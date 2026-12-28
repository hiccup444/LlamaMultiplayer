using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // Let the game focus the board with a controller. Its auto-sizing would cover the next house.
    sealed class GreenBoard:MonoBehaviour,IPointerClickHandler,IPointerEnterHandler,IPointerExitHandler
    {
        internal MapAreaClick area;
        internal Action choose;
        internal string pin;
        internal static void Link(MapController map,RectTransform rect,Action choose,string pin=null)
        {
            var area=rect.gameObject.AddComponent<MapAreaClick>();
            area.enabled=false;
            area.controller=map;
            var board=rect.gameObject.AddComponent<GreenBoard>();
            board.area=area;
            board.choose=choose;
            board.pin=pin;
        }
        public void OnPointerClick(PointerEventData e)=>area.OnPointerClick(e);
        public void OnPointerEnter(PointerEventData e)=>area.SetFocused(true);
        public void OnPointerExit(PointerEventData e)=>area.SetFocused(false);
    }

    [DefaultExecutionOrder(100)]
    sealed partial class GreenMap:MonoBehaviour
    {
        MapController map;
        RectTransform town,page;
        Texture2D paper;
        Sprite gate;
        MapAreaClick sample;
        Color ink;
        TextMeshProUGUI[] cottages;
        TextMeshProUGUI entrance,back,farm,water;
        RectTransform leftTurn,rightTurn;
        Locale locale;
        Session session;
        float next;

        internal bool Open=>page && page.gameObject.activeSelf;

        [HarmonyPatch(typeof(MapController),"OnEnable")]
        static class MapTab
        {
            static void Postfix(MapController __instance)
            {
                var s=Plugin.Current;
                if(s?.running!=true || s.homes==null || !__instance.dragController)return;
                if(!__instance.TryGetComponent(out GreenMap book))book=__instance.gameObject.AddComponent<GreenMap>();
                book.Show(__instance,s);
            }
        }

        // The game already routes mouse clicks and controller selection through ToggleArea.
        [HarmonyPatch(typeof(MapController),"ToggleArea")]
        static class Select
        {
            static bool Prefix(MapController __instance,RectTransform area)
            {
                if(!area || !area.TryGetComponent(out GreenBoard board))return true;
                if(!__instance.dragController.ClickIsMisaim)board.choose();
                return false;
            }
        }

        // Both the roof and the sign should say "remove pin" when the cursor moves over them.
        [HarmonyPatch(typeof(MapController),"AreaId")]
        static class Hint
        {
            static void Postfix(RectTransform area,ref string __result)
            {
                if(area && area.TryGetComponent(out GreenBoard board) && board.pin!=null)__result=board.pin;
            }
        }

        static RectTransform Box(Transform parent,string name,Vector2 at,Vector2 size)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.anchoredPosition=at;
            rect.sizeDelta=size;
            return rect;
        }

        TextMeshProUGUI Board(Transform parent,string name,Vector2 at,float width,Action choose,int slot=0)
        {
            var rect=Box(parent,name,at,new Vector2(width,17));
            var bg=rect.gameObject.AddComponent<Image>();
            bg.sprite=sample.GetComponent<Image>().sprite;
            var label=Box(rect,"Name",Vector2.up,new Vector2(width-7,13)).gameObject.AddComponent<TextMeshProUGUI>();
            var caption=sample.GetComponentInChildren<TMP_Text>(true);
            label.font=caption.font;
            label.color=caption.color;
            label.fontStyle=FontStyles.Bold;
            label.fontSize=10;
            label.enableAutoSizing=true;
            label.fontSizeMax=10;
            label.fontSizeMin=6;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.overflowMode=TextOverflowModes.Ellipsis;
            label.alignment=TextAlignmentOptions.Center;
            label.richText=false;
            label.raycastTarget=false;
            Link(rect,choose,slot);
            return label;
        }

        void Link(RectTransform rect,Action choose,int slot=0)
        {
            GreenBoard.Link(map,rect,choose,slot>0?district+slot:null);
        }

        void Show(MapController owner,Session s)
        {
            map=owner;
            session=s;
            showing=this;
            if(!entrance)
            {
                sample=map.GetComponentInChildren<MapAreaClick>(true);
                if(!sample)return;
                ink=sample.GetComponentInChildren<TMP_Text>(true).color;
                town=(RectTransform)map.dragController.transform;
                gate=Street.Gate();
                entrance=Board(town,"The Green",new Vector2(-54,-44),50,Enter);
                var badge=Marker(Vector2.zero);
                badge.SetParent(entrance.transform.parent,false);
                badge.anchoredPosition=new Vector2(-26,1);
                var here=map.dragController.curLocationRt.GetComponent<CurLocation>();
                leftTurn=Marker(here.GetPosition(Street.FarmTurn));
                rightTurn=Marker(here.GetPosition(Street.WaterTurn));
            }
            entrance.transform.parent.gameObject.SetActive(true);
            leftTurn.gameObject.SetActive(true);
            rightTurn.gameObject.SetActive(true);
            Words();
            if(Homes.Inside>0 || s.area=="MainScene" && s.hero && Street.Contains(s.hero.transform.position))Enter();
        }

        RectTransform Marker(Vector2 point)
        {
            var rect=Box(town,"Turn",point,new Vector2(13,13));
            rect.gameObject.AddComponent<Image>().sprite=gate;
            Link(rect,Enter);
            return rect;
        }

        void Words()
        {
            locale=Loc.CurrentLocale;
            entrance.text=Language.Say("The Green");
            if(!page)return;
            back.text="< "+Language.Say("Town & farm");
            farm.text=Language.Say("Farmhouse");
            water.text=Language.Say("Waterfront");
        }

        void Enter()
        {
            if(!page)
            {
                page=Box(town,"The Green map",Vector2.zero,town.rect.size);
                var lawn=page.gameObject.AddComponent<RawImage>();
                lawn.texture=paper=Street.DrawMap();
                Street.MapHouses(page,gate,(image,slot)=>Link(image,()=>Guide(slot),slot));
                cottages=new TextMeshProUGUI[Homes.Count];
                for(int i=0;i<cottages.Length;i++)
                {
                    int slot=i+1;
                    var at=Street.OnMap(Street.Door(slot));
                    cottages[i]=Board(page,"Door "+slot,new Vector2(at.x,i<4?116:-24),78,()=>Guide(slot),slot);
                }
                back=Board(page,"Return",new Vector2(-166,-131),78,()=>Leave(null));
                farm=Board(page,"Farmhouse",new Vector2(48,-131),62,()=>Leave(leftTurn));
                water=Board(page,"Waterfront",new Vector2(191,33),63,()=>Leave(rightTurn));
                Words();
            }
            page.gameObject.SetActive(true);
            map.Preview(null,false);
            map.RefreshPins();
            Frame(null);
            Refresh();
        }

        void Leave(RectTransform turn)
        {
            page.gameObject.SetActive(false);
            map.RefreshPins();
            Frame(turn);
        }

        void Frame(RectTransform turn)
        {
            if(!map.zoom)return;
            var points=turn?new[]{(Vector2)turn.localPosition}:new[]{town.rect.min,town.rect.max};
            map.dragController.FrameRoute(points,town,map.zoom,true);
        }

        void LateUpdate()
        {
            if(!entrance || session==null)return;
            if(session!=Plugin.Current || !session.running){OnDisable();return;}
            if(locale!=Loc.CurrentLocale)Words();
            if(!Open)return;
            if(map.locationDropdown.IsOpen || map.animalDropdown.IsOpen || map.townsfolkDropdown.IsOpen)
            {
                Leave(null);
                return;
            }
            if(page.GetSiblingIndex()!=town.childCount-1)page.SetAsLastSibling();
            if(Time.unscaledTime>=next)Refresh();
        }

        void Refresh()
        {
            next=Time.unscaledTime+.25f;
            for(int i=0;i<cottages.Length;i++)
            {
                string text=Language.Say(Homes.Sign(i+1));
                if(cottages[i].text!=text)cottages[i].text=text;
                cottages[i].color=MapPinArrow.IsPinned(district+(i+1))?new Color32(26,113,67,255):ink;
            }
            Players();
        }

        void OnDisable()
        {
            if(showing==this)showing=null;
            if(entrance)entrance.transform.parent.gameObject.SetActive(false);
            if(leftTurn)leftTurn.gameObject.SetActive(false);
            if(rightTurn)rightTurn.gameObject.SetActive(false);
            if(page)page.gameObject.SetActive(false);
            session=null;
        }

        void OnDestroy()
        {
            if(paper)Destroy(paper);
            if(gate){Destroy(gate.texture);Destroy(gate);}
        }
    }
}
