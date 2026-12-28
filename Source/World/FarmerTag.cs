using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    sealed class FarmerTag
    {
        internal readonly RectTransform tag;
        internal Vector2? at;
        readonly TextMeshProUGUI label;
        RectTransform face,point;
        string look;

        internal FarmerTag(Session s,RectTransform map,MapController book,string id)
        {
            tag=s.plugin.ui.MapTag(map,out label);
            if(s.people.ContainsKey(id))GreenBoard.Link(book,tag,()=>s.LocateFriend(id));
            else
            {
                tag.GetComponent<Image>().raycastTarget=false;
                point=new GameObject("Spot",typeof(RectTransform)).GetComponent<RectTransform>();
                point.SetParent(tag,false);
                point.sizeDelta=Vector2.one*6;
                point.localRotation=Quaternion.Euler(0,0,45);
                var dot=point.gameObject.AddComponent<Image>();
                dot.raycastTarget=false;
                dot.color=new Color32(255,205,70,255);
                point.gameObject.AddComponent<Outline>().effectColor=new Color32(84,44,44,255);
            }
        }

        // Move the label around a crowd, but leave the mark where the player clicked.
        internal void Place(Rect box,Vector2 here)
        {
            tag.pivot=(here-box.position)/box.size;
            tag.anchoredPosition=here;
            if(point)point.anchoredPosition=(here-box.center)/tag.localScale.x;
        }

        internal void Show(Session s,string id,string text,Member farmer=null)
        {
            label.color=s.tracking==id?new Color32(255,228,125,255):Color.white;
            var activity=farmer==null?null:Farmers.Activity(farmer);
            if(activity!=null)text+="\n"+Language.Say(activity);
            bool changed=farmer!=null && look!=farmer.look && Portrait(s,farmer.look);
            if(!changed && label.text==text)return;
            label.text=text;
            var size=label.GetPreferredValues(text);
            float room=face?18:0;
            size.x=Mathf.Min(87-room,size.x);
            label.rectTransform.sizeDelta=size+Vector2.right*2;
            label.rectTransform.anchoredPosition=Vector2.right*room/2;
            tag.sizeDelta=new Vector2(size.x+room+9,Mathf.Max(size.y+3,room+2));
        }

        // Use the same front view as the inventory. Rebuild only after a change of clothes.
        bool Portrait(Session s,string next)
        {
            if(!s.hero || string.IsNullOrEmpty(next))return false;
            BodyPartManager parts=null;
            foreach(var socket in s.hero.gearSockets)
                if(socket && socket.bodyPartManager){parts=socket.bodyPartManager;break;}
            if(!parts || !parts.bodySprite)return false;
            var farmer=JsonUtility.FromJson<Player.Appearance>(next);
            if(farmer==null)return false;
            if(face)Object.Destroy(face.gameObject);
            look=next;
            face=new GameObject("Portrait",typeof(RectTransform)).GetComponent<RectTransform>();
            face.SetParent(tag,false);
            face.anchorMin=face.anchorMax=new Vector2(0,.5f);
            face.anchoredPosition=Vector2.right*11;
            face.sizeDelta=Vector2.one*18;
            face.gameObject.AddComponent<RectMask2D>();
            void Layer(Sprite sprite,int color)
            {
                if(!sprite)return;
                var image=new GameObject(sprite.name,typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(face,false);
                image.raycastTarget=false;
                image.sprite=sprite;
                if(s.hero.colors.colorDictionary.TryGetValue(color,out var tint))image.color=tint.color;
                image.rectTransform.sizeDelta=sprite.rect.size;
                image.rectTransform.anchoredPosition=Vector2.down*7;
            }
            Layer(parts.bodySprite,farmer.skinColorId);
            Layer(parts.GetTops(farmer.topsName)?.bodyPartSprite,farmer.topsColorId);
            Layer(parts.eyes.bodyPartSprite,farmer.eyeColorId);
            Layer(parts.GetHairStyle(farmer.hairStyleName)?.bodyPartSprite,farmer.hairColorId);
            Layer(parts.GetAccessories(farmer.accessoryName)?.bodyPartSprite,farmer.accessoryColorId);
            return true;
        }
    }
}
