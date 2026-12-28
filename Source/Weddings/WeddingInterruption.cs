using HarmonyLib;
using UnityEngine;
using TMPro;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(DialogueManager),"DisplayChoices")]
    static class BeforeYes
    {
        static bool Prefix(DialogueManager __instance,string[] choices) =>
            Plugin.Current?.HoldAnswer(__instance,choices)!=true;
    }

    internal sealed partial class Session
    {
        string[] answer;
        Transform guest;
        Vector3 seat;
        float answerBy,questionAt;
        CanvasGroup hiddenBox;
        float boxAlpha;
        bool boxRaycasts;
        bool replied;

        internal bool HoldAnswer(DialogueManager box,string[] choices)
        {
            if(mine==null || mine.asked || mine.dates.Count==0 || !venue ||
                box!=venue.grandpa.dialogueManager || box.curDialogue!=venue.dialogue[3])return false;
            mine.asked=true;
            answer=choices;
            answerBy=0;
            var action=box.dialogueBox.transform.Find("ActionText");
            if(action)action.gameObject.SetActive(false);
            return true;
        }

        internal void SpeakUp(bool yes)
        {
            if(replied || visit==null || !visit.waiting || !visit.dates.Contains(Me))return;
            replied=true;
            WeddingMessage(visit,yes?"wait":"quiet");
        }

        void HideQuestion()
        {
            // Closing the box tells the wedding coroutine to move on.
            var dialog=Attending?captions:venue.grandpa.dialogueManager;
            if(!dialog || !dialog.dialogueBox)return;
            var panel=dialog.dialogueBox;
            hiddenBox=panel.GetComponent<CanvasGroup>() ?? panel.AddComponent<CanvasGroup>();
            boxAlpha=hiddenBox.alpha;
            boxRaycasts=hiddenBox.blocksRaycasts;
            hiddenBox.alpha=0;
            hiddenBox.blocksRaycasts=false;
        }

        void RestoreQuestion()
        {
            if(!hiddenBox)return;
            hiddenBox.alpha=boxAlpha;
            hiddenBox.blocksRaycasts=boxRaycasts;
            hiddenBox=null;
        }

        void Interruption(Ceremony w)
        {
            if(answer!=null && answerBy==0)
            {
                // Give guests time to read the question even if the couple skips ahead.
                if(Unpaused<questionAt+4f)return;
                answerBy=Unpaused+8;
                WeddingMessage(w,"pause");
            }
            if(w.waiting && w==visit && !replied && w.dates.Contains(Me) && Unpaused<w.until)
            {
                plugin.ui.AskToSpeak(this,w.until-Unpaused);
                return;
            }
            if(w.interrupter!=null)
            {
                float t=Unpaused-w.jumped;
                var actor=audience.Guest(w.interrupter);
                if(!hiddenBox)HideQuestion();
                if(actor && guest!=actor){guest=actor;seat=actor.position;}
                if(t<Ceremony.walkAt)
                {
                    if(!actor){plugin.ui.ClearBubble();return;}
                    float jump=Mathf.Sin(Mathf.PI*Mathf.Min(1,t/.48f))*.78f;
                    actor.position=seat+Vector3.up*(jump+.19f);
                    plugin.ui.Speech(actor,t<1.2f?"Wait!":t<2.25f?"...":"Nevermind.");
                    return;
                }
                if(t<Ceremony.pauseAt)
                {
                    plugin.ui.ClearBubble();
                    if(actor)audience.WalkOut(w.interrupter,seat,t-Ceremony.walkAt);
                    return;
                }
                if(w.walkedOut==null)
                {
                    // They can still watch the rest of the wedding.
                    w.walkedOut=w.interrupter;
                    if(actor)actor.gameObject.SetActive(false);
                    guest=null;
                }
                if(t<Ceremony.walkoutTime)
                {
                    plugin.ui.Speech(venue.grandpa.transform,"...");
                    return;
                }
                guest=null;
                RestoreQuestion();
                w.interrupter=null;
                w.until=Unpaused;
            }
            plugin.ui.ClearBubble();
            if(answer==null)return;
            if(w.until==0 && Unpaused<answerBy)return; // waiting for the host
            if(w.waiting && w.dates.Count>0 && Unpaused<w.until)return;

            // Let the game's original choice finish the vows.
            var choices=answer;
            answer=null;
            WeddingMessage(w,"resume");
            var box=venue.grandpa.dialogueManager;
            var action=box.dialogueBox.transform.Find("ActionText");
            if(action)action.gameObject.SetActive(true);
            box.DisplayChoices(choices);
        }

        void ClearInterruption()
        {
            plugin.ui.ClearVows();
            RestoreQuestion();
            questionAt=0;
            answer=null;
            guest=null;
            replied=false;
            plugin.ui.ClearBubble();
        }
    }

    internal sealed partial class CoopMenu
    {
        RectTransform bubble,speechBox;
        TextMeshProUGUI words;
        bool asking;
        float shownAt;
        int secondsShown;

        internal void ClearBubble()
        {
            if(bubble)Object.Destroy(bubble.gameObject);
            bubble=null;
            asking=false;
        }

        internal void AskToSpeak(Session s,float left)
        {
            if(!bubble)
            {
                asking=true;
                shownAt=Time.unscaledTime;
                secondsShown=-1;
                bubble=Canvas("Speak up");
                var panel=Box(bubble,"Question",408,110);
                panel.anchoredPosition=new Vector2(-350,185);
                ImageAt(panel,board).color=new Color(.96f,.8f,.73f);
                words=Caption(Box(panel,"Question",400,40,24),"",23);
                void Choice(string label,int x,bool yes)
                {
                    var rect=Box(panel,label,188,44);
                    rect.anchoredPosition=new Vector2(x,-22);
                    WeddingChoice(rect,label,yes).onClick.AddListener(()=>{if(!Covering)s.SpeakUp(yes);});
                }
                Choice("Wait!",-97,true);
                Choice("Stay quiet",97,false);
            }
            int seconds = Mathf.CeilToInt(left);
            if (seconds != secondsShown)
            {
                secondsShown = seconds;
                words.text = WeddingLabel(Language.Say("Speak up?  (Enter / A)")) + "   " + seconds;
            }
            if(Covering || Time.unscaledTime-shownAt<.2f)return;
            if (BackKey()) s.SpeakUp(false);
            else if (ChooseKey()) s.SpeakUp(true);
        }

        internal void Speech(Transform actor,string line)
        {
            if(asking)ClearBubble();
            if(!bubble)
            {
                bubble=Canvas("Wedding guest speech");
                speechBox=Box(bubble,"Speech",182,50);
                ImageAt(speechBox,board).color=new Color(1,.93f,.85f);
                words=Caption(speechBox,line,24);
                words.color=new Color(.53f,.25f,.24f);
            }
            var screen=Camera.main.WorldToScreenPoint(actor.position+Vector3.up*2.47f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(bubble,screen,null,out var at);
            speechBox.sizeDelta=new Vector2(line=="..."?92:182,50);
            speechBox.anchoredPosition=new Vector2(Mathf.Clamp(at.x,100-view.x/2,view.x/2-100),
                Mathf.Clamp(at.y,0,view.y/2-50));
            words.text=Language.Say(line);
        }
    }
}
