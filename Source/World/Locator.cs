using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace LlamaCoop
{
    sealed class Pointer : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Arrow(mesh,1f,new Color32(104,49,55,255));
            Arrow(mesh,.7f,new Color32(255,209,94,255));
        }

        static void Arrow(VertexHelper mesh,float size,Color32 tint)
        {
            int i=mesh.currentVertCount;
            mesh.AddVert(new Vector3(19,0)*size,tint,Vector2.zero);
            mesh.AddVert(new Vector3(-15,15)*size,tint,Vector2.zero);
            mesh.AddVert(new Vector3(-8,0)*size,tint,Vector2.zero);
            mesh.AddVert(new Vector3(-15,-15)*size,tint,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }
    }

    internal sealed partial class CoopMenu
    {
        RectTransform compass,tag,arrow;
        TextMeshProUGUI friend;
        string lastArea,lastName;
        bool lastTurn,lastGreen;
        string lastActivity;
        int lastDistance=-1;

        void BuildLocator()
        {
            compass=Canvas("Find farmer");
            tag=Box(compass,"Farmer",180,46);
            var panel=ImageAt(tag,board);
            panel.color=new Color32(255,224,208,255);
            panel.raycastTarget=false;
            friend=Caption(tag,"",22);
            friend.textWrappingMode=TextWrappingModes.NoWrap;
            friend.overflowMode=TextOverflowModes.Ellipsis;
            friend.color=new Color32(102,49,56,255);
            arrow=Box(tag,"Direction",40,40);
            arrow.gameObject.AddComponent<Pointer>().raycastTarget=false;
            lastName=null;
        }

        void Locator(Session s)
        {
            if(s==null || s.tracking==null || !s.people.TryGetValue(s.tracking,out var target))
            {
                if(compass)Object.Destroy(compass.gameObject);
                return;
            }
            bool visible=s.FreeToMove();
            if(compass && compass.gameObject.activeSelf!=visible)compass.gameObject.SetActive(visible);
            if(!visible)return;
            if(!compass)BuildLocator();
            var camera=Camera.main;
            if(!camera)return;
            bool same=target.area!=null && target.area==s.area && !target.watching && target.Positioned;
            var bounds=view/2;
            var at=new Vector2(0,bounds.y-130);
            int distance=-1;
            bool point=false,turn=false;
            if(same)
            {
                var guest=s.avatars.Guest(s.tracking);
                Vector2 pos=guest?(Vector2)guest.position:new Vector2(target.x,target.y);
                Vector2 here=s.hero.transform.position;
                if(s.area=="MainScene")
                {
                    var step=Street.Waypoint(here,pos);
                    turn=step!=pos;
                    pos=step;
                }
                var offset=pos-here;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(compass,camera.WorldToScreenPoint(pos),null,out var screen);
                point=Mathf.Abs(screen.x)>bounds.x*.9f || Mathf.Abs(screen.y)>bounds.y*.84f;
                if(point)
                {
                    distance=Mathf.RoundToInt(offset.magnitude);
                    var dir=offset.normalized;
                    float edge=(turn?165:90)+27;
                    float w=Mathf.Max(1,bounds.x-edge-(dir.x>0?148:43));
                    float h=Mathf.Max(1,bounds.y-(dir.y>0?180:137));
                    float dx=Mathf.Abs(dir.x),dy=Mathf.Abs(dir.y);
                    at=dir/Mathf.Max(.0001f,Mathf.Max(dx/w,dy/h));
                    if(at.x<330-bounds.x)at.y=Mathf.Min(at.y,bounds.y-250);
                    arrow.anchoredPosition=dir/Mathf.Max(.001f,Mathf.Max(dx/edge,dy/47));
                    arrow.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg);
                }
                else distance=-2;
            }
            if(arrow.gameObject.activeSelf!=point)arrow.gameObject.SetActive(point);
            if(tag.anchoredPosition!=at)tag.anchoredPosition=at;
            string activity=Farmers.Activity(target);
            if(turn==lastTurn && target.OnGreen==lastGreen && target.name==lastName && lastDistance==distance &&
               lastArea==target.area && lastActivity==activity)return;
            lastGreen=target.OnGreen;
            lastTurn=turn;
            lastArea=target.area;lastActivity=activity;lastName=target.name;lastDistance=distance;
            tag.sizeDelta=new Vector2(same && !turn?180:330,46);
            friend.rectTransform.sizeDelta=tag.sizeDelta-Vector2.right*22;
            string location=turn?Farmers.Status(target):point?distance+" away":same?"Nearby":Farmers.Status(target);
            friend.text=target.name+" | "+Language.Say(activity??location);
        }
    }
}
