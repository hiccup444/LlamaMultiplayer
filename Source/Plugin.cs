using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

[assembly: System.Reflection.AssemblyVersion(LlamaCoop.Plugin.Version)]

namespace LlamaCoop
{
    [BepInPlugin("sniccup.llama.multiplayer","Llama Multiplayer",Version)]
    [BepInDependency(WardrobeApi.id,BepInDependency.DependencyFlags.SoftDependency)]
    internal sealed class Plugin : BaseUnityPlugin
    {
        internal const string Version="1.0.0";
        internal static Session Current;
        internal readonly FirstPickups pickups = new FirstPickups();
        internal Saves saves;
        internal AccountListCreator menu;
        internal CoopMenu ui;
        ConfigEntry<KeyboardShortcut> drop;
        internal ConfigEntry<KeyboardShortcut> chat,holdOn;
        internal ConfigEntry<bool> names;
        internal FarmInvites invites;
        Harmony hooks;
        string error;
        internal string notice;
        internal string SaveWarning
        {
            get
            {
                if(!saves.failing)return null;
                if(Current!=null && !Current.Hosting)return "The last farm couldn't be saved. Trying again.";
                const string retry="Couldn't save the farm. Trying again.";
                return quitting && Current==null?retry+" Quit again to close without saving.":retry;
            }
        }
        float until, retry;
        bool creator,quitting,backAtTitle,canRejoin;
        internal Rejoin rejoin;
        internal bool background;
        internal bool Creating => creator;
        float opened;
        // KeyboardShortcut.IsDown says no while any other key is held, like the ones for walking.
        internal static bool Pressed(KeyboardShortcut keys)
        {
            if (Keyboard.current == null || keys.MainKey == KeyCode.None) return false;
            if (!UnityInput.Current.GetKeyDown(keys.MainKey)) return false;
            foreach(var held in keys.Modifiers)
                if(!UnityInput.Current.GetKey(held))return false;
            return true;
        }

        internal void Trace(string text) => Logger.LogInfo(text);
        internal void Warn(string text,Exception e) => Logger.LogWarning(text+": "+e);
        const float noteTime=4,lettersPerSecond=30;
        internal void Note(string text){ui?.AddLine(text,false);notice=text;until=Time.unscaledTime+Mathf.Max(noteTime,text.Length/lettersPerSecond);Logger.LogInfo(text);}
        // "lost" means joining again could work.
        internal void Fail(string reason,bool lost=false)
        {
            if(error==null)canRejoin=lost;
            if(Current!=null)Current.disconnected=true;
            error=reason??"The session ended.";
        }
        void Awake()
        {
            drop=Config.Bind("Controls","Drop",new KeyboardShortcut(KeyCode.F8),"Drop one held item.");
            chat=Config.Bind("Controls","Chat",new KeyboardShortcut(KeyCode.T),"Open the chat.");
            holdOn=Config.Bind("Controls","Wait",new KeyboardShortcut(KeyCode.Backspace),"Ask the group to wait before it leaves a maze floor.");
            names=Config.Bind("Display","Player names",true,"Show names above other players.");
            Application.wantsToQuit+=ReadyToQuit;
            background=Application.runInBackground;
            saves=new Saves(Application.persistentDataPath);
            SlotGuard.solo=new SoloMenu(this);
            rejoin=new Rejoin(this);
            invites=new FarmInvites(this);
            ui=new CoopMenu(this);
            hooks=new Harmony("sniccup.llama.multiplayer");
            try
            {
                hooks.PatchAll(typeof(Plugin).Assembly);
                WardrobeApi.Connect(this,hooks);
            }
            catch(Exception e){hooks.UnpatchSelf();enabled=false;Warn("Co-op couldn't start",e);}
        }

        void Update()
        {
            try
            {
                if(error!=null)
                {
                    var why=error;error=null;
                    string farm=canRejoin && Current?.running==true && !Current.Hosting?Current.Title:null;
                    if(Current!=null)End(true);
                    if(!canRejoin || !rejoin.Waiting)Note(why);
                    if(farm!=null)rejoin.Lost(farm);
                    else rejoin.Failed(canRejoin);
                }
                if((!menu || !ui.Installed) && Time.unscaledTime>=retry && SceneManager.GetActiveScene().name=="MainMenu")
                {
                    retry=Time.unscaledTime+1;
                    menu=Native.Find<AccountListCreator>();
                    if(menu)
                    {
                        pickups.AtTitle(menu);
                        ui.Install();
                    }
                }
                if(creator && menu && Time.unscaledTime>opened+.8f && !menu.birthModal.activeInHierarchy) End(false);
                if(Time.unscaledTime>until || Current?.ChangingDay==true || Current?.WaitingToJoin==true || Current?.Connecting==true)notice=null;
                invites.Tick();
                rejoin.Tick();
                ui.Tick();
                Current?.Update();
                ui.PauseNotice(Current);
                if(Current!=null && Current.running && !Current.InBed && !Current.WaitingForMorning && !ui.open && Pressed(drop.Value)) Current.Drop(1);
                if(quitting)KeepPlaying();
                bool retrying=saves.failing;
                saves.Tick();
                if(saves.problem!=null)
                {
                    if(!retrying)Warn(saves.problem,null);
                    saves.problem=null;
                }
                if(quitting && Finished)Application.Quit();
            }
            catch(Exception e){Warn("Co-op stopped",e);Fail("Something went wrong, so co-op had to stop. BepInEx/LogOutput.log says why.");}
        }

        bool Finished => (Current==null || !Current.running || Current.disconnected) && !saves.Unfinished;

        internal void SessionStarted()
        {
            // A failed invite can be over before the next Update.
            quitting=backAtTitle=false;
            Application.runInBackground=true;
        }

        // They started a solo game while the last farm was still saving.
        void KeepPlaying()
        {
            bool title=Current==null && SceneManager.GetActiveScene().name=="MainMenu";
            bool making=menu && menu.birthModal.activeInHierarchy;
            if(title && !making){backAtTitle=true;return;}
            if(!backAtTitle)return;
            quitting=backAtTitle=false;
            if(Current==null)Application.runInBackground=background;
        }

        // The last changes still have to reach the host, or everyone else.
        bool ReadyToQuit()
        {
            // Quitting again only gives up on a save that keeps failing.
            if(Finished || quitting && Current==null && saves.failing)return true;
            quitting=true;
            backAtTitle=false;
            Application.runInBackground=true; // or a window without focus never gets to finish
            Current?.LeaveFarm();
            return false;
        }

        internal void Create(Action submit)
        {
            ui.Hide();
            opened=Time.unscaledTime;
            creator=true;
            ui.TitleInput(false);
            menu.gameObject.SetActive(true);
            menu.birthModal.GetComponent<CharacterCreation>().Open(()=>{creator=false;ui.TitleInput(true);submit();},false,null,true);
        }

        internal void Host(string id,int copy=-1,int backup=0,string offlineOwner=null)
        {
            if(Current!=null)return;
            if(offlineOwner==null && !SteamManager.Initialized){Note("Open Steam to host a farm.");return;}
            // Opening one now could load an old copy or replace the save that's waiting.
            if(saves.Unfinished){Note("The last farm is still saving. Try again in a moment.");return;}
            ui.Hide();
            rejoin.Stop();
            invites.Clear();
            var s=StartSession();
            if(s==null)return;
            if(offlineOwner!=null)
            {
                Application.runInBackground=background;
                s.link=new OfflineFarm(offlineOwner);
                OpenFarm(s,id,copy,backup);
                return;
            }
            var link=new SteamLink(()=>OpenFarm(s,id,copy,backup),Fail,s.Gone);
            s.link=link;
            link.Host();
            Note("Opening a farm...");
        }

        internal async void OpenFarm(Session s,string id,int copy,int backup)
        {
            if(Current!=s)return;
            try
            {
                if(id!=null) s.Host(saves.Open(id,s.Me,backup));
                else if(copy>=0)
                {
                    var saved=await PlatformManager.Instance.LoadFile(copy+"_save.dat");
                    if(Current!=s)return;
                    if(saved.LoadResult!=LoadResult.Success)throw new IOException("Couldn't read that save.");
                    var world=s.native.Import(s.Me,saved.Data);
                    SoloSlot.CopyFrom(copy,world);
                    world.rules=FarmRules.Read(copy);
                    s.Host(world);
                }
                else Create(()=>{if(Current==s)NewFarm(s);});
            }
            catch(Exception e)
            {
                if(Current!=s)return;
                Warn("Host",e);
                Fail(e is InvalidOperationException || e is IOException?e.Message:"That farm couldn't be opened. BepInEx/LogOutput.log says why.");
            }
        }

        internal void NewFarm(Session s)
        {
            var container=new ISavableContainer();
            for(int i=0;i<s.native.game.objects.Count;i++) container.JsonStates.Add(s.native.Capture(i));
            var world=s.native.Import(s.Me,JsonUtility.ToJson(container));
            world.rules=new Dictionary<string,string>();
            s.Host(world,true);
        }
        Session StartSession()
        {
            try {return Current=new Session(this,menu);}
            catch(Exception e)
            {
                Warn("Opening co-op",e);
                Fail(e is InvalidOperationException?e.Message:"Couldn't open the farm. Check BepInEx/LogOutput.log.");
                return null;
            }
        }

        internal void Join(CSteamID room)
        {
            if(Current!=null || !SteamManager.Initialized)return;
            ui.Hide();
            invites.Clear();
            rejoin.Remember(()=>Join(room));
            var s=StartSession();
            if(s==null)return;
            s.visiting=true;
            var link=new SteamLink(s.Join,Fail,s.Gone);
            s.link=link;
            link.Join(room);
        }
        internal void End(bool back)
        {
            ui.Hide();
            if(creator)
            {
                // Finishing a farmer for a farm that's gone would start one nobody saves.
                if(menu)menu.birthModal.SetActive(false);
                ui.TitleInput(true);
            }
            creator=false;
            var session=Current;
            Current=null;
            ui.ClearChat();
            try {session?.Dispose();}
            finally
            {
                if(quitting)Application.runInBackground=true;
                if(back && (!quitting || saves.Unfinished) && SceneManager.GetActiveScene().name!="MainMenu") Loader.Load(Loader.Scene.MainMenu);
            }
        }
        // Usually the farm closed and the writer finished before Unity gets here.
        void OnApplicationQuit()
        {
            if(Current==null)return;
            bool host=Current.Hosting;
            End(false);
            if(host && saves.Unfinished)saves.Flush();
        }
        void OnDestroy(){Application.wantsToQuit-=ReadyToQuit;invites?.Close();ui?.Close();hooks?.UnpatchSelf();}
    }
}
