using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        Ceremony offer,prompt;
        RectTransform inviteCard;

        void Style(Session s)
        {
            var canvas=s.GameMenu?s.GameMenu:s.venue?s.venue.canvasController:null;
            if(!canvas)return;
            var notice=canvas.notification;
            if(!notice)return;
            var background=notice.GetComponent<Image>();
            var sample=notice.GetComponentInChildren<Button>(true);
            if(background && background.sprite)board=background.sprite;
            if(sample && sample.image && sample.image.sprite)button=sample.image.sprite;
            var text=notice.GetComponentInChildren<TMPro.TMP_Text>(true);
            if(text && text.font){font=text.font;ink=text.color;}
        }

        internal void Invitation(Session s)
        {
            var w=s.Invitation;
            if(w==null && offer==null)return;
            if(offer!=w || !s.FreeToAttend || open || s.Incoming)
            {
                if(inviteCard)Object.Destroy(inviteCard.gameObject);
                inviteCard=null;
                offer=w;
            }
            if(inviteCard || w==null || open || s.Incoming || !s.FreeToAttend)return;
            Style(s);
            inviteCard=Canvas("Wedding invite");
            var card=Box(inviteCard,"Invitation",520,113,248);
            ImageAt(card,board).color=new Color(1,.84f,.76f);
            Caption(Box(card,"Couple",475,43,24),w.couple+" are getting married!",26);
            var watch=Box(card,"Watch",280,43,-22);
            watch.anchoredPosition=new Vector2(-77,-22);
            ImageAt(watch,button).color=new Color(1,.83f,.51f);
            Caption(watch,"Watch  (F7 / Select)",22);
            watch.gameObject.AddComponent<Button>().onClick.AddListener(()=>s.Attend(w));
            var pass=Box(card,"Pass",135,43,-22);
            pass.anchoredPosition=new Vector2(142,-22);
            ImageAt(pass,button).color=new Color(1,.76f,.75f);
            Caption(pass,"Pass",22);
            pass.gameObject.AddComponent<Button>().onClick.AddListener(()=>w.declined=true);
        }

        void Answer(Session s,Ceremony w)
        {
            Begin(w.couple+"'s wedding");
            Option("Watch the ceremony",()=>s.Attend(w));
            Option("Pass",()=>{w.declined=true;Hide();});
            Show();
            prompt=w;
        }

        internal void LeaveButton(Session s)
        {
            Style(s);
            var exit=Box(Canvas("Wedding guest"),"Leave",220,49,298);
            exit.anchoredPosition=new Vector2(-378,298);
            ImageAt(exit,button).color=new Color(1,.8f,.72f);
            Caption(exit,"Leave wedding",22);
            exit.gameObject.AddComponent<Button>().onClick.AddListener(s.LeaveWedding);
        }
    }
}
