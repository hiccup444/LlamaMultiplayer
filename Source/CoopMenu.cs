using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using TMPro;
using Steamworks;

namespace LlamaCoop
{
    internal sealed partial class CoopMenu
    {
        readonly Plugin plugin;
        RectTransform surface,card;
        internal TMP_FontAsset font;
        internal Sprite board,button;
        Color ink;
        Button launch;
        ArrowButtonSet titleButtons;
        LocaleSelect languages;
        internal bool Installed => titleText;
        internal bool Starting => !Installed || Trailer.LogoShowing || languages && languages.isActiveAndEnabled;
        internal bool OnSign => open || titleButtons && titleButtons.update;
        bool? oldHighlight, oldInput;
        readonly List<Button> rows=new List<Button>();
        readonly List<(string label,Action action)> choices=new List<(string,Action)>();
        TextMeshProUGUI toast;
        float noteSize;
        bool noteAboveMenu;
        const float noticeHeight = 82;
        string title;
        const int perPage=6;
        int focus,page;
        int heldDirection;
        float repeatAt;
        bool moving;
        internal bool open => surface;
        internal CoopMenu(Plugin plugin){this.plugin=plugin;WishUponALlama.Localization.Loc.OnLocaleChanged+=Retitle;}

        internal void Close()
        {
            WishUponALlama.Localization.Loc.OnLocaleChanged-=Retitle;
            ClearPause();
        }

        static RectTransform Box(Transform parent,string name,float w,float h,float y=0)
        {
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent,false);
            rect.sizeDelta=new Vector2(w,h);
            rect.anchoredPosition=new Vector2(0,y);
            return rect;
        }
        static Image ImageAt(RectTransform r,Sprite sprite)
        {
            var image=r.gameObject.AddComponent<Image>();
            image.sprite=sprite;
            image.type=Image.Type.Sliced;
            return image;
        }
        TextMeshProUGUI Caption(RectTransform parent,string label,float size)
        {
            var rect=Box(parent,"Label",parent.sizeDelta.x-22,parent.sizeDelta.y);
            var t=rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;t.richText=false;t.fontSize=size;t.fontStyle=FontStyles.Bold;
            t.enableAutoSizing=true;t.fontSizeMin=size*.55f;t.fontSizeMax=size;
            t.color=ink;t.alignment=TextAlignmentOptions.Center;
            t.text=Language.Say(label);t.raycastTarget=false;
            return t;
        }
        internal void Install()
        {
            var root=GameObject.Find("Canvas/Sign");
            if(!root)return;
            languages=Native.Find<LocaleSelect>();
            var sign=root.transform;
            var original=(RectTransform)sign.Find("Setting");
            var style=original.GetComponentInChildren<TMP_Text>(true);
            font=style.font;ink=style.color;
            var notice=sign.parent.Find("Notification Background/Notification");
            board=notice.GetComponent<Image>().sprite;
            button=notice.Find("Cancel").GetComponent<Image>().sprite;
            if(sign.Find("Multiplayer"))return;
            var rect=Box(sign,"Multiplayer",original.sizeDelta.x,original.sizeDelta.y);
            rect.anchorMin=original.anchorMin;rect.anchorMax=original.anchorMax;
            rect.pivot=original.pivot;rect.localScale=original.localScale;
            var sample=original.GetComponent<Image>();
            var image=ImageAt(rect,sample.sprite);
            image.color=sample.color;
            rect.gameObject.tag="noHoverUI";
            launch=rect.gameObject.AddComponent<Button>();
            launch.targetGraphic=image;
            launch.colors=original.GetComponent<Button>().colors;
            launch.onClick.AddListener(Main);
            var text=Caption(rect,"Multiplayer",style.fontSize);
            text.fontSharedMaterial=style.fontSharedMaterial;
            titleText=text;
            FontOverride.SweepSoon(text);
            rect.SetSiblingIndex(original.GetSiblingIndex());
            var arrows=titleButtons=sign.GetComponent<ArrowButtonSet>();
            if(arrows) foreach(var list in new[]{arrows.buttonList,arrows.defaultButtonList})
                if(list!=null && !list.Contains(launch))list.Insert(Math.Max(0,list.IndexOf(original.GetComponent<Button>())),launch);
            Layout();
        }
        void Layout()
        {
            var sign=launch.transform.parent;
            var all=new[]{"Load","Multiplayer","Setting","Mods","Wishlist","Bug","Quit"}.Select(s=>sign.Find(s)).Where(t=>t).ToArray();
            Vector3 first=all.First().localPosition,last=all.Last().localPosition;
            for(int i=0;i<all.Length;i++) all[i].localPosition=Vector3.Lerp(first,last,i/(float)(all.Length-1));
        }

        bool playerList;
        int shownVersion;
        int openedFrame=-1;
        Action back;
        void Begin(string header,Action parent=null)
        {
            // Interact at a door opens the menu before Update gets the same press.
            if(!open)openedFrame=Time.frameCount;
            back=parent??Hide;
            wantsPayments=playerList=friendList=false;choices.Clear();title=header;page=focus=0;
        }
        void Option(string label,Action action)=>choices.Add((label,action));
        internal void Main()
        {
            if(Plugin.Current!=null){Manage();return;}
            // The language picker and the title sign use the same controls.
            if(Starting || !OnSign || !plugin.menu || plugin.menu.gameObject.activeInHierarchy || plugin.Creating)return;
            Begin("Multiplayer");
            Option("Host",Host);
            Option("Join",Friends);
            Option("Back",Hide);
            Show();
        }
        internal void LostConnection(string farm)
        {
            Begin("Lost connection to "+farm,()=>{plugin.rejoin.Stop();Hide();});
            Option("Retry now",plugin.rejoin.Try);
            Option("Return to main menu",back);
            Show();
        }
        void Host()
        {
            Begin("Host",Main);
            Option("Create new world",()=>plugin.Host(null));
            Option("Copy singleplayer world",Copies);
            Option("Load world",()=>Farms(0));
            Option("Back",back);
            Show();
        }
        void Farms(int backup)
        {
            Begin(backup==0?"Load world":"Backups",backup==0?(Action)Host:()=>Farms(0));
            int broken=0;
            if(SteamManager.Initialized)
            foreach(var id in plugin.saves.List(backup!=0))
            {
                for(int i=backup;i<=(backup==0?0:Saves.lastBackup);i++)
                {
                    int b=i;
                    try
                    {
                        var written=b>0?plugin.saves.Written(id,b):default;
                        var f=plugin.saves.Preview(id,SteamUser.GetSteamID().ToString(),b);
                        string label=f.title+" | Day "+f.savedDay;
                        if(b>0)label+=" | "+Saves.Label(b,written);
                        void Open()
                        {
                            // The last farm may have still been saving, and that moves the backups along.
                            if(b>0 && plugin.saves.Written(id,b)!=written)Farms(backup);
                            else plugin.Host(id,-1,b);
                        }
                        bool updated=f.build!=Application.version;
                        Option(label,()=>{
                            if(updated)ConfirmUpdate(b,Open);
                            else Open();
                        });
                    }
                    catch(Exception e)
                    {
                        plugin.Warn("Couldn't list a farm",e);
                        if(b==backup)broken++;
                    }
                }
            }
            if(!SteamManager.Initialized)title=noSteam;
            else if(choices.Count==0)title=backup==0?"No co-op worlds yet":"No backups yet";
            if(broken>0 && backup==0)Option(broken==1?"1 farm couldn't be read":broken+" farms couldn't be read",()=>{
                plugin.Note("Try a backup. BepInEx/LogOutput.log says what went wrong.");
                Farms(1);
            });
            if(backup==0)Option("Backups",()=>Farms(1));
            Option("Back",back);
            Show();
        }
        void ConfirmUpdate(int backup,Action open)
        {
            Begin("The game updated since this save",()=>Farms(backup==0?0:1));
            Option(backup==0?"Back up and load":"Load",open);
            Option("Back",back);
            Show();
        }
        void Copies()
        {
            Begin("Copy singleplayer world",Host);
            foreach(var pair in plugin.menu.accounts.accountDict)
            {
                int slot=pair.Key;
                if(slot!=Native.slot)Option(pair.Value.name,()=>plugin.Host(null,slot));
            }
            if(choices.Count==0)title="No singleplayer worlds to copy";
            Option("Back",back);Show();
        }
        void Manage()
        {
            var s=Plugin.Current;
            if(s==null) {Hide();return;}
            string heading=s.running?s.Title:"Multiplayer";
            if(s.Offline)heading+=" (offline)";
            Begin(heading);
            if(s.running)
            {
                if(s.Hosting && s.paused)Option("Resume",()=>{s.Pause(false);Hide();});
                if(s.meetup.caller!=null && s.meetup.calledUntil>s.Now && s.people.TryGetValue(s.meetup.caller,out var farmer))
                {
                    var id=s.meetup.caller;
                    Option("Find "+farmer.name+" | Called you",()=>{
                        s.meetup.caller=null;
                        if(s.tracking!=id)s.LocateFriend(id);
                        Hide();
                    });
                }
                if(s.Descending)Option("Ask the group to wait",()=>{Hide();s.HoldOn();});
                Option("Players ("+s.people.Count+"/8)",Players);
                if(s.Hosting && s.link is SteamLink link)
                {
                    Option("Invite friends",()=>SteamFriends.ActivateGameOverlayInviteDialog(link.room));
                    Option(link.privateRoom?"Reopen lobby":"Close lobby",()=>{
                        if(SteamMatchmaking.SetLobbyJoinable(link.room,link.privateRoom))link.privateRoom=!link.privateRoom;
                        else plugin.Note("Steam couldn't change the lobby. Try again.");
                        Manage();
                    });
                }
                if(s.Hosting && !s.paused)
                    Option(s.Offline?"Pause":"Pause for everyone",()=>{s.Pause(true);Hide();});
                if(!s.Offline)Option("Chat",()=>{Hide();OpenChat();});
                Option("Money history",AskPayments);
                Option("Save farm"+s.receipts.Age,()=>{Hide();s.receipts.RequestSave();});
            }
            Option(s.Hosting && s.running?"Save and close farm":"Leave farm",Leave);
            Option("Back",Hide);
            Show();
        }
        readonly List<string> listed = new List<string>();

        void Players()
        {
            ListPlayers();
            Show();
        }

        void ListPlayers()
        {
            var session = Plugin.Current;
            int ready = session.people.Values.Count(p => p.ready);
            Begin("Players   |   " + ready + " of " + session.people.Count + " in bed", Manage);
            listed.Clear();
            playerList = true;
            shownVersion = session.rosterVersion;
            foreach (var pair in session.people)
            {
                var member = pair.Value;
                var partner = session.Together(pair.Key);
                string label = member.name + (pair.Key == session.Me ? " (You)" : "") + " | " + Farmers.Status(member);
                if (partner != null) label += " | " + partner.status;
                listed.Add(pair.Key);
                Option(label, () =>
                {
                    if (pair.Key == session.Me) Hide();
                    else PlayerPage(session, pair.Key);
                });
            }
            foreach (var pair in session.Couples)
            {
                var id = pair.Other(session.Me);
                if (id == null || session.people.ContainsKey(id)) continue;
                listed.Add(id);
                Option(pair.Name(id) + " | " + pair.status + " (offline)", () => PlayerPage(session, id));
            }
            if (session.Hosting && session.farm.banned.Count > 0) Option("Banned (" + session.farm.banned.Count + ")", () => Banned(session));
            Option("Back", Manage);
        }

        void RefreshPlayers()
        {
            int oldPage = page;
            int index = page * perPage + focus;
            bool more = choices.Count > perPage && focus == rows.Count - 1;
            bool backSelected = !more && index == choices.Count - 1;
            string selected = !more && index < listed.Count ? listed[index] : null;
            ListPlayers();

            // The last page can have fewer than six people above More.
            if (more && choices.Count > perPage)
            {
                page = Mathf.Min(oldPage, (choices.Count - 1) / perPage);
                Show();
                Focus(rows.Count - 1);
                return;
            }

            if (selected != null)
            {
                int current = listed.IndexOf(selected);
                if (current >= 0) index = current;
                else openedFrame = Time.frameCount;
            }
            else if (backSelected || more) index = choices.Count - 1;
            else index = listed.Count;

            index = Mathf.Min(index, choices.Count - 1);
            page = index / perPage;
            Show();
            Focus(index % perPage);
        }

        static readonly Vector2 view=new Vector2(1280,720);

        RectTransform Canvas(string name,bool menu=false)
        {
            var r=Box(null,name,1280,720);
            var c=r.gameObject.AddComponent<Canvas>();
            c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=30000;
            var scale=r.gameObject.AddComponent<CoopScale>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=view/(menu?MenuScale.UserScale:1);
            FontOverride.SweepSoon(c);
            r.gameObject.AddComponent<GraphicRaycaster>();
            return r;
        }
        void HoldTitle()
        {
            if(oldHighlight.HasValue)return;
            // The sign still takes input behind the panel.
            oldHighlight=HoverArrow.Suppressed;
            HoverArrow.Suppressed=true;
            if(titleButtons)
            {
                oldInput=titleButtons.update;
                titleButtons.update=false;
            }
        }
        // Character creation opens over the title buttons, which would still take Enter and Space.
        internal void TitleInput(bool on)
        {
            foreach(var set in new[]{plugin.menu?plugin.menu.arrowButtonSet:null,plugin.menu?plugin.menu.selfArrowButtonSet:null})
                if(set)set.update=on;
        }

        // Updating the prompt can turn Interact back on. The hotbar listens on its own.
        [HarmonyPatch]
        static class Interaction
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(InteractionManager),"InQuietPeriod");
                yield return AccessTools.Method(typeof(InteractionManager),"IsBackgroundActive");
                yield return AccessTools.Method(typeof(InventoryHotBar),"MenuBlocked");
            }

            static void Postfix(ref bool __result)
            {
                if(!__result && Plugin.Current?.plugin.ui?.Covering==true)__result=true;
            }
        }

        InputProvider silenced;
        int lastOpen=-1;
        // The key that closed the menu shouldn't also answer something behind it.
        internal bool Covering => open || Typing || Time.frameCount-lastOpen<=1 || Plugin.Current?.paused==true;

        // Walking, the map and the game's own menus stop listening until this one closes.
        void SilenceGame()
        {
            if(open || Typing)
            {
                lastOpen=Time.frameCount;
                var input=Session.Controls();
                if(input!=null && input._input.Player.enabled)
                {
                    silenced=input;
                    input.DisablePlayer();
                }
                return;
            }
            if(silenced==null || Time.frameCount-lastOpen<=2)return;
            if(BackKey(true) || ChooseKey(true) || Gamepad.current?.selectButton.isPressed==true)return;
            // A cutscene may have started meanwhile.
            var playing=Plugin.Current;
            if(playing!=null && (playing.Watching || playing.hero && playing.hero.blockAllActions))return;
            if(silenced==Session.Controls() && Plugin.Current?.heldControls==null)silenced.EnablePlayer();
            silenced=null;
        }

        internal void Hide()
        {
            if(oldHighlight.HasValue) HoverArrow.Suppressed=oldHighlight.Value;
            if(titleButtons && oldInput.HasValue) titleButtons.update=oldInput.Value;
            oldHighlight=oldInput=null;
            if(surface) {surface.gameObject.SetActive(false);UnityEngine.Object.Destroy(surface.gameObject);}
            if(moving && Plugin.Current?.hero && !Plugin.Current.Watching) Plugin.Current.hero.canMove=true;
            moving=false;
            reviewing=null;
            prompt=null;
            surface=null;rows.Clear();
            Plugin.Current?.PauseForMenu(false);
            menuInput=null;
            wantsPayments=false;
        }

        void Show()
        {
            Hide();
            var hero = Plugin.Current?.hero;
            if (hero && hero.canMove) { moving = true; hero.canMove = false; }
            surface = Canvas("Co-op", true);
            Plugin.Current?.PauseForMenu(true);
            menuInput = Session.Controls();
            // Another action can be bound to the same button.
            if (Plugin.Current?.running == true) SilenceGame();
            HoldTitle();
            ImageAt(surface, null).color = new Color(.08f, .04f, .09f, .68f);
            var buttons = choices.Skip(page * perPage).Take(perPage).ToList();
            int pages = (choices.Count + perPage - 1) / perPage;
            if (pages > 1)
            {
                buttons.Add(($"More  {page + 1} / {pages}", () =>
                {
                    page = (page + 1) % pages;
                    Show();
                }));
            }
            // Leave the buttons in place when a message comes in.
            float scale = MenuScale.UserScale;
            float available = (720 - noticeHeight - 30) / scale;
            float step = Mathf.Min(64, (available - 125) / buttons.Count);
            float height = 125 + buttons.Count * step;
            float top = (360 - noticeHeight - 18) / scale;
            card = Box(surface, "Panel", 555, height, Mathf.Min(0, top - height / 2));
            ImageAt(card, board).color = new Color(.95f, .78f, .70f);
            Caption(Box(card, "Title", 475, 55, height / 2 - 53), title, 35);
            int i = 0;
            foreach (var entry in buttons)
            {
                var rect = Box(card, entry.label, 420, step - 8, height / 2 - 116 - step * i++);
                var bg = ImageAt(rect, button);
                var choice = rect.gameObject.AddComponent<Button>();
                choice.targetGraphic = bg;
                choice.navigation = new Navigation { mode = Navigation.Mode.None };
                choice.onClick.AddListener(() => entry.action());
                Caption(rect, entry.label, 27);
                rows.Add(choice);
            }
            focus = 0;
            Focus(0);
        }

        void Focus(int delta)
        {
            focus = (focus + rows.Count + delta) % rows.Count;
            for (int i = 0; i < rows.Count; i++)
                rows[i].image.color = i == focus ? new Color(1, .86f, .53f) : new Color(1, .83f, .85f);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        internal void Tick()
        {
            var session = Plugin.Current;
            if (!surface && !morning && oldHighlight.HasValue) Hide();
            if (open && friendList && Time.unscaledTime >= checkFriends) Friends(false);
            if (session?.running == true || silenced != null) SilenceGame();

            UpdateNotice(session);
            MazeProgress(session);
            Locator(session);
            if (ChatBox(session)) return;
            if (BedNotice(session) || MorningNotice(session)) return;
            if (open && playerList && session != null && shownVersion != session.rosterVersion)
                RefreshPlayers();
            PartnerNotice(session);
            if (launch && Time.frameCount % 60 == 0 && launch.transform.parent.Find("Mods") && launch.transform.GetSiblingIndex() > 0)
            {
                Layout();
                launch = null;
            }
            MenuInput(session);
        }

        void UpdateNotice(Session session)
        {
            var message = plugin.notice;
            if (message == null && session?.ChangingDay != true && session?.Connecting != true && session?.WaitingToJoin != true)
                message = plugin.SaveWarning;
            if (message != null && !toast && font)
            {
                var root = Canvas("Co-op notices");
                root.GetComponent<Canvas>().sortingOrder = 30001;
                var box = Box(root, "Notice", 580, 55, 275);
                ImageAt(box, board).raycastTarget = false;
                toast = Caption(box, "", 22);
            }
            if (!toast) return;
            string note = Language.Say(message);
            if (note == null)
            {
                UnityEngine.Object.Destroy(toast.canvas.gameObject);
                toast = null;
                return;
            }
            var panel = (RectTransform)toast.transform.parent;
            float x = open && session?.paused == true ? (pauseWidth + pauseGap) / 2 : 0;
            if (toast.text == note && noteSize == toast.fontSizeMax && noteAboveMenu == open && panel.anchoredPosition.x == x) return;
            noteAboveMenu = open;

            noteSize = toast.fontSizeMax;
            toast.text = note;
            const float shortest = 55, padding = 22;
            float width = 580;
            float height = Mathf.Max(shortest, toast.GetPreferredValues(note, width - padding, 0).y + padding);
            if (height > noticeHeight)
            {
                width = 800;
                height = Mathf.Clamp(toast.GetPreferredValues(note, width - padding, 0).y + padding, shortest, noticeHeight);
            }
            // Leave the date and health bar visible while you're outside the menu.
            float y = x > 0 ? pauseTop : (open ? 350 : 248) - height / 2;
            panel.anchoredPosition = new Vector2(x, y);
            panel.sizeDelta = new Vector2(width, height);
            toast.rectTransform.sizeDelta = new Vector2(width - padding, height);
        }

        void MenuInput(Session session)
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (prompt != null && (prompt.ended || session?.Watching == true)) Hide();
            if (session?.Watching == true && !session.paused)
            {
                if (session.Attending && !asking && BackKey()) session.LeaveWedding();
                return;
            }
            if (open && Time.frameCount == openedFrame) return;
            if (kb?.f7Key.wasPressedThisFrame == true || pad?.selectButton.wasPressedThisFrame == true)
            {
                if (open) Hide();
                else if (requestCard) Review(session);
                else if (inviteCard && offer != null) Answer(session, offer);
                else if (session != null || plugin.menu) Main();
                return;
            }
            if (!open) return;
            if (BackKey()) { back(); return; }
            if (ChooseKey()) { rows[focus].onClick.Invoke(); return; }
            int dir = MenuDirection();
            if (dir != 0 && (dir != heldDirection || Time.unscaledTime >= repeatAt))
            {
                bool held = dir == heldDirection;
                if (!held || focus + dir >= 0 && focus + dir < rows.Count) Focus(dir);
                repeatAt = Time.unscaledTime + (held ? InputProvider.NavRepeatInterval : InputProvider.NavRepeatDelay);
            }
            heldDirection = dir;
        }
    }
}
