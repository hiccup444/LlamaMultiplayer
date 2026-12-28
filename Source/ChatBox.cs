using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LlamaCoop
{
    // Chat sits in the corner for a few seconds. Opening it also shows the last notices.
    internal sealed partial class CoopMenu
    {
        struct Line
        {
            internal string text;
            internal bool spoken;
            internal float at;
        }

        const int kept=50,shownOpen=12,shownIdle=5;
        const float chatTime=10; // seconds
        const float chatWidth=430,chatLeft=30,chatBottom=155;
        readonly List<Line> lines=new List<Line>();
        RectTransform chat;
        TextMeshProUGUI said;
        TMP_InputField typing;
        string shownLines;
        float shownSize;
        TMP_FontAsset shownFont;
        int typedAt;

        internal bool Typing => typing;

        internal void AddLine(string text,bool spoken)
        {
            if(!spoken)text=Language.Say(text);
            if(string.IsNullOrEmpty(text) || !spoken && lines.Count>0 && lines[lines.Count-1].text==text)return;
            lines.Add(new Line{text=text,spoken=spoken,at=Time.unscaledTime});
            if(lines.Count>kept)lines.RemoveAt(0);
        }

        internal void ClearChat()
        {
            CloseChat();
            lines.Clear();
        }

        // Someone may be naming an animal or writing in their journal.
        static bool WritingElsewhere()
        {
            var field=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
            return field && field.GetComponent<TMP_InputField>();
        }

        bool CanChat(Session s) => s!=null && s.running && !s.paused && !s.Watching && font && !Typing && !WritingElsewhere() &&
            (s.InBed || s.WaitingForMorning && !s.ReadingSummary || !open && s.GameMenu && !s.GameMenu.open);

        internal void OpenChat()
        {
            if(!CanChat(Plugin.Current))return;
            DrawChat();
            var box=ChatRow("Message",40,chatBottom-48);
            ImageAt(box,board).color=new Color(1,.9f,.82f);
            var area=Box(box,"Text Area",chatWidth-28,34);
            area.gameObject.AddComponent<RectMask2D>();
            var text=Caption(area,"",21);
            text.enableAutoSizing=false;
            text.alignment=TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode=TextWrappingModes.NoWrap;
            text.rectTransform.sizeDelta=area.sizeDelta;
            typing=box.gameObject.AddComponent<TMP_InputField>();
            typing.textViewport=area;
            typing.textComponent=text;
            typing.fontAsset=font;
            typing.pointSize=21;
            typing.richText=false;
            typing.characterLimit=Chat.longest;
            typing.lineType=TMP_InputField.LineType.SingleLine;
            typing.caretColor=ink;
            typing.customCaretColor=true;
            typedAt=Time.frameCount;
        }

        internal void CloseChat()
        {
            if(!typing)return;
            typing.gameObject.SetActive(false);
            Object.Destroy(typing.gameObject);
            typing=null;
        }

        RectTransform ChatRow(string name,float height,float bottom)
        {
            var box=Box(chat,name,chatWidth,height);
            box.pivot=Vector2.zero;
            box.anchoredPosition=new Vector2(chatLeft,bottom)-view/2;
            return box;
        }

        void DrawChat()
        {
            if(chat)return;
            chat=Canvas("Co-op chat");
            chat.GetComponent<Canvas>().sortingOrder=30002;
            var box=ChatRow("Lines",20,chatBottom);
            var back=ImageAt(box,null);
            back.color=new Color(.08f,.04f,.09f,.6f);
            back.raycastTarget=false;
            said=Caption(box,"",19);
            said.enableAutoSizing=false;
            said.color=new Color(1,.95f,.9f);
            said.alignment=TextAlignmentOptions.BottomLeft;
            shownLines=null;
        }

        // Returns whether the keyboard belongs to the chat right now.
        bool ChatBox(Session s)
        {
            if(s==null || !s.running || s.Offline)
            {
                CloseChat();
                if(chat)Object.Destroy(chat.gameObject);
                chat=null;
                return false;
            }
            var keys=Keyboard.current;
            bool wasTyping=Typing;
            if(wasTyping)
            {
                // The key that opened it would end up in the message.
                if(Time.frameCount==typedAt+1)typing.ActivateInputField();
                bool send=keys?.enterKey.wasPressedThisFrame==true || keys?.numpadEnterKey.wasPressedThisFrame==true;
                if(send)s.chat.Say(typing.text);
                bool back = keys?.escapeKey.wasPressedThisFrame == true || PadBack();
                if(send || back || s.paused || s.Watching || s.ReadingSummary)CloseChat();
            }
            else if(Plugin.Pressed(plugin.chat.Value))OpenChat();

            if(!Typing && (open || s.Watching || s.ReadingSummary || s.PersonalScene ||
                s.GameMenu && s.GameMenu.open && !s.InBed && !s.WaitingForMorning))
            {
                if(chat)chat.gameObject.SetActive(false);
                return wasTyping;
            }

            var recent=(Typing?lines.Skip(Mathf.Max(0,lines.Count-shownOpen)):
                lines.Where(l=>l.spoken && Time.unscaledTime-l.at<chatTime).Reverse().Take(shownIdle).Reverse()).Select(l=>l.text);
            string now=string.Join("\n",recent);
            if(now=="" && !Typing)
            {
                if(chat)chat.gameObject.SetActive(false);
                return wasTyping;
            }
            DrawChat();
            chat.gameObject.SetActive(true);
            // The game can change the font a frame after we open chat.
            if(now!=shownLines || shownSize!=said.fontSize || shownFont!=said.font)
            {
                shownLines=now;
                shownSize=said.fontSize;
                shownFont=said.font;
                const float padding=14,tallest=400;
                float height=Height();
                // Long messages wrap. Leave out the oldest ones instead of running off the screen.
                while(height>tallest && now.Contains("\n"))
                {
                    now=now.Substring(now.IndexOf('\n')+1);
                    height=Height();
                }
                float Height() => now==""?0:said.GetPreferredValues(now,chatWidth-padding,0).y+padding;
                said.text=now;
                var box=(RectTransform)said.transform.parent;
                box.sizeDelta=new Vector2(chatWidth,height);
                said.rectTransform.sizeDelta=new Vector2(chatWidth-padding,height-padding/2);
            }
            return wasTyping || Typing;
        }
    }
}
