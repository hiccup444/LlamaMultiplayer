using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        RectTransform requestCard,vowCard;
        PlayerInvite reviewing,shown;
        bool saidYes;
        float vowsAt;

        void PlayerPage(Session s,string id)
        {
            var pair=s.Together(id);
            bool online=s.people.TryGetValue(id,out var player);
            if(!online && pair==null){Players();return;}
            var name=online?player.name:pair.Name(id);
            Begin(name+(pair==null?"":" | "+pair.status),Players);
            void Ask(string action)
            {
                Hide();
                if(!s.FreeToAttend || !s.Nearby(id)){plugin.Note("Stand together outside of menus and minigames.");return;}
                s.Partner(action,id);
            }
            void Confirm(string question,string action)
            {
                Begin(question,()=>PlayerPage(s,id));
                Option("Cancel",()=>PlayerPage(s,id));
                Option("Confirm",()=>{Hide();s.Partner(action,id);});
                Show();
            }
            if(online)
            {
                Option(s.tracking==id?"Stop tracking":"Find "+name,()=>{s.LocateFriend(id);Hide();});
                Option("Call "+name+" over",()=>{s.meetup.Call(id);Hide();});
                bool free=!player.promised && !s.people[s.Me].promised;
                var plan=s.plan;
                if(plan!=null && plan.Includes(id))
                {
                    if(s.Incoming)Option("Review invitation",()=>Review(s));
                    else Option("Withdraw invitation",()=>{Hide();s.Partner("cancel",id,plan.id);});
                }
                else if(pair==null)
                {
                    if(free)Option("Ask out",()=>Ask("date"));
                    else Option("Unavailable to date",()=>plugin.Note("One of you is engaged or married."));
                }
                else if(pair.status==Relationship.Dating && free)Option("Propose",()=>Ask("propose"));
                else if(pair.status==Relationship.Married)
                {
                    if(pair.home!=s.Me && (s.Hosting || Homes.Own>0))
                        Option("Invite to move in",()=>Ask("share"));
                    if(pair.home!=null)Option("Have a child together",()=>Ask("baby"));
                }
                else if(pair.status==Relationship.Engaged)Option("Start wedding",()=>Ask("ceremony"));
            }
            if(pair?.status==Relationship.Dating)
                Option("Break up",()=>Confirm("Break up with "+name+"?","break up"));
            if(pair?.status==Relationship.Engaged)
                Option("Call off engagement",()=>Confirm("Keep dating "+name+" instead?","cancel engagement"));
            if(pair?.status==Relationship.Married)
            {
                if(pair.home!=null)Option("Live separately",()=>Confirm("Go back to separate houses?","separate"));
                Option("Divorce",()=>Confirm("Divorce "+name+"?","divorce"));
            }
            if(online && s.Hosting)
            {
                Option("Kick",()=>ConfirmRemoval("Kick "+name+"? They can rejoin.","Kick",()=>s.Kick(id)));
                Option("Ban",()=>ConfirmRemoval("Ban "+name+" from this farm?","Ban",()=>s.Ban(id)));
            }
            Option("Back",Players);
            Show();
        }

        void ConfirmRemoval(string question,string label,System.Action remove)
        {
            Begin(question,Players);
            Option("Cancel",Players);
            Option(label,()=>{remove();Players();});
            Show();
        }

        void Banned(Session s)
        {
            Begin("Select a farmer to unban",Players);
            foreach(string id in s.farm.banned)
                Option(s.farm.players.TryGetValue(id,out var f)?f.name:id,()=>{s.Unban(id);Players();});
            Option("Back",Players);
            Show();
        }

        string Question(Session s)
        {
            var name=s.people[s.plan.from].name;
            if(s.plan.action=="date")return name+" wants to date you!";
            if(s.plan.action=="propose")return name+" is proposing to you!";
            if(s.plan.action=="share")return "Move in with "+name+" and share a mailbox?";
            if(s.plan.action=="baby")return "Have a child with "+name+"?";
            return name+" is ready to get married. Start now?";
        }

        void Review(Session s)
        {
            var r=s.plan;
            if(!s.Incoming || !s.people.ContainsKey(r.from))return;
            Begin(Question(s));
            Option(r.action=="share"?"Move in":r.action=="baby"?"Have a child":r.action=="date"?"Start dating":r.action=="propose"?"Accept proposal":"Go to the wedding",()=>{
                Hide();
                if(s.plan!=r || !s.FreeToAttend || !s.Nearby(r.from))
                {
                    plugin.Note("Stand together and try again.");
                    return;
                }
                s.Partner("yes",r.from,r.id);
            });
            Option("Decline",()=>{Hide();s.Partner("no",r.from,r.id);});
            Option("Back",Hide);
            Show();
            reviewing=r;
        }

        void PartnerNotice(Session s)
        {
            if(reviewing!=null && (!open || reviewing!=s?.plan))
            {
                reviewing=null;
                if(open)Hide();
            }
            bool display=s!=null && s.Incoming && !open && s.FreeToAttend && s.people.ContainsKey(s.plan.from);
            if(requestCard && (!display || shown!=s.plan))Object.Destroy(requestCard.gameObject);
            if(!display || requestCard)return;
            shown=s.plan;
            Style(s);
            requestCard=Canvas("Relationship invitation");
            var panel=Box(requestCard,"Request",550,115,240);
            ImageAt(panel,board).color=new Color(1,.84f,.76f);
            Caption(Box(panel,"Question",515,43,24),Question(s),25);
            var read=Box(panel,"Review",320,46,-22);
            ImageAt(read,button).color=new Color(1,.84f,.53f);
            Caption(read,"Review  (F7 / Select)",22);
            read.gameObject.AddComponent<Button>().onClick.AddListener(()=>Review(s));
        }

        internal void ClearVows()
        {
            if(vowCard)Object.Destroy(vowCard.gameObject);
            vowCard=null;
            saidYes=false;
        }

        // The old shortcuts are part of the translated line.
        static string WeddingLabel(string line)
        {
            int at = line.LastIndexOf("  (", System.StringComparison.Ordinal);
            return at < 0 ? line : line.Substring(0, at);
        }

        Button WeddingChoice(RectTransform rect, string label, bool yes)
        {
            ImageAt(rect,button).color = yes ? new Color(1,.84f,.53f) : new Color(1,.8f,.83f);
            var choice = rect.gameObject.AddComponent<Button>();
            choice.navigation = new Navigation { mode = Navigation.Mode.None };
            var caption = Caption(rect,label,21);
            var input = Bindings;
            if (input == null) return choice;

            var player = input._input.Player;
            string key = null, pad = null;
            foreach (var control in (yes ? player.Interact : player.Escape).controls)
            {
                if (!(control is ButtonControl)) continue;
                if (control.device is Keyboard) key ??= control.shortDisplayName ?? control.displayName;
                if (control.device is Gamepad) pad ??= control.shortDisplayName ?? control.displayName;
            }
            var hint = key == null ? pad : pad == null ? key : key + " / " + pad;
            caption.text = WeddingLabel(caption.text) + (hint == null ? "" : "  (" + hint + ")");
            return choice;
        }

        internal void VowChoice(Session s,Ceremony w)
        {
            if(w.stage!=Vows.Answer || w.interrupter!=null)
            {
                ClearVows();
                return;
            }
            void AnswerVow(bool yes)
            {
                if(Covering || w.ended || w.stage!=Vows.Answer || saidYes || Time.unscaledTime<vowsAt+.3f)return;
                ClearVows();
                saidYes=true;
                s.Partner(yes?"yes":"later",id:w.id);
            }
            if(!vowCard)
            {
                vowsAt=Time.unscaledTime;
                vowCard=Canvas("Wedding vows");
                var row=Box(vowCard,"Answer",490,71);
                row.anchoredPosition=new Vector2(350,-40);
                ImageAt(row,board).color=new Color(1,.84f,.76f);
                if(saidYes)
                {
                    Caption(row,"Waiting for your partner...",24);
                    return;
                }
                void Choice(string label,int x,bool yes)
                {
                    var rect=Box(row,label,222,46);
                    rect.anchoredPosition=new Vector2(x,0);
                    WeddingChoice(rect,label,yes).onClick.AddListener(()=>AnswerVow(yes));
                }
                Choice("Yes!  (Enter / A)",-116,true);
                Choice("Not yet  (Esc / B)",116,false);
            }
            if(Covering)return;
            if (BackKey()) AnswerVow(false);
            else if (ChooseKey()) AnswerVow(true);
        }
    }
}
