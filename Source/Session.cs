using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LlamaCoop
{
    internal sealed partial class Session : IDisposable
    {
        internal readonly Plugin plugin;
        internal readonly Native native;
        internal readonly Saves saves;
        internal ILink link;
        string farmName;
        bool newFarmer;
        internal string Title => Hosting ? farm.title : farmName ?? "Multiplayer";
        internal Farm farm;
        PartnerHost partners;
        internal bool Busy => paused || skipping;
        internal string load, area, simulation, token;
        internal long epoch;
        internal bool running, started, pending, paused, closed, disconnected;
        bool schedules;
        long lastFrame, frame;
        internal string Me => link.Me;
        internal bool Hosting => link != null && Me == link.Owner;
        internal bool Offline => link is OfflineFarm;
        internal Dictionary<string, Member> people = new Dictionary<string, Member>();
        readonly Dictionary<int, long> versions = new Dictionary<int, long>();
        readonly Dictionary<int, string> sent = new Dictionary<int, string>();
        readonly Areas rooms = new Areas();
        internal readonly HashSet<int> married = new HashSet<int>();
        readonly List<int> taken = new List<int>();
        readonly WorldItems ground = new WorldItems();
        internal readonly Avatars avatars = new Avatars();
        internal readonly LocalArea local = new LocalArea();
        internal readonly ChestAccess chestAccess;
        internal readonly OrderQueue orders;
        internal readonly SaveReceipts receipts;
        internal readonly Newborns newborns;
        internal readonly Meetup meetup;
        internal readonly Forage forage;
        internal readonly Geese geese;
        internal readonly FarmClock farmClock;
        internal readonly Chat chat;
        internal readonly Whereabouts whereabouts;
        internal readonly Switches switches;
        internal CharacterManager Townsfolk => local.manager;
        internal PlayerMovement hero;
        internal TimeController clock;
        long sequence;
        internal readonly FarmerSteps steps;
        float pulse, requestTime;
        const float stepSeconds = .05f, clockSeconds = 1, scanSeconds = .25f;
        const float actorSeconds = .12f, herdSeconds = .08f, appearanceSeconds = 2;
        const float autosaveSeconds = 5 * 60;
        float nextScan, nextSave, nextStep, nextClock, nextActors, nextHerd, nextRoster, lastHost;
        internal float Now => Time.realtimeSinceStartup;

        readonly PackList wardrobe;

        internal Session(Plugin plugin, AccountListCreator menu)
        {
            this.plugin = plugin;
            wardrobe = WardrobeApi.Check();
            saves = plugin.saves;
            native = new Native(menu);
            chestAccess = new ChestAccess(this);
            orders = new OrderQueue(this, sent);
            receipts = new SaveReceipts(this);
            newborns = new Newborns(this);
            meetup = new Meetup(this);
            forage = new Forage(this);
            geese = new Geese(this);
            farmClock = new FarmClock(this);
            steps = new FarmerSteps(this, rooms);
            chat = new Chat(this);
            whereabouts = new Whereabouts(this);
            switches = new Switches(this);
            messages = new Messages(this, chestAccess, receipts, newborns, meetup, forage,
                geese, farmClock, steps, chat, whereabouts, switches);

            try
            {
                Closet.Enter();
                plugin.SessionStarted();
            }
            catch
            {
                // Current isn't set until the constructor returns.
                WardrobeApi.Leave();
                throw;
            }
        }
        internal void Host(Farm world, bool fresh = false)
        {
            if (world.host != Me) throw new InvalidOperationException("Only the original host can open this farm.");
            TraitRows.Check(world);
            Closet.Check(world);
            WardrobeApi.FarmSettings(wardrobe);
            CheckBuild(world);
            farm = world;
            adoptions = farm.adoptions;
            farm.CountAwards();
            partners = new PartnerHost(this);
            if (world.seed == 0) world.seed = Seeds.For(0, world.id);
            worldSeed = world.seed;
            if (world.inForest) { world.groupRun++; world.inForest = false; }
            groupRun = world.groupRun;
            if (world.players.TryGetValue(Me, out var owner)) soloRun = owner.soloRun;
            bestFloor = farm.deepest;
            LoadRules();
            if (world.delays != null) routes.Restore(world.delays, world.shared[Native.clock]);
            token = Guid.NewGuid().ToString("N");
            people.Add(Me, new Member { name = farm.players[Me].name, token = token, number = NextNumber() });
            ground.visible = farm.drops;
            BringBackAll();
            Roster();
            started = true;
            if (fresh)
            {
                native.game.account.selectedId = Native.slot;
                HarmonyLib.AccessTools.Method(typeof(CustomMonoBehaviour), "GSMLoadScriptableObjectsComplete").Invoke(null, null);
                Loader.Load(Loader.Scene.StartingScene);
            }
            else native.Begin(plugin.menu, world.View(Me));
        }

        void CheckBuild(Farm world)
        {
            var layout = native.Layout();
            if (world.layout == null || !world.layout.SequenceEqual(layout))
                throw new InvalidOperationException(Saves.changedLayout);
            if (world.build != Application.version)
            {
                plugin.Trace($"Opening a farm from {world.build} in {Application.version}");
                saves.KeepOriginal(world.id);
                world.build = Application.version;
            }
        }

        const float silenceSeconds = 45, slowAnswerSeconds = 8, lobbySeconds = 20;
        const float pingSeconds = 3, cacheWaitSeconds = .25f;
        bool wiped;
        readonly float opened = Time.realtimeSinceStartup;
        Visit priorVisit;
        float waitForDisk;
        string greeting; // the same for every try at joining once
        internal bool visiting; // joining someone, even before Steam says who

        internal void Join()
        {
            lastHost = Now;
            greeting = Guid.NewGuid().ToString("N");
            priorVisit = new Visit(Application.persistentDataPath, link.Owner, Me, wardrobe?.CacheKey);
            waitForDisk = Now + cacheWaitSeconds;
            Greet();
        }

        // Steam can drop the first hello while the lobby updates.
        void Greet()
        {
            if (!priorVisit.Ready && Now < waitForDisk) return;
            pulse = Now + pingSeconds;
            var hello = new Parcel { op = "hello", version = Wire.Version, instance = greeting, wardrobe = wardrobe };
            priorVisit.Offer(hello);
            try { link.Send(link.Owner, Wire.Pack(hello), true); }
            catch (InvalidOperationException)
            {
                // close the old Steam connection before trying again
                link.Close(link.Owner);
                pulse = Now + 1;
            }
        }

        internal void Save(string data = null, bool newDay = false)
        {
            if (!Hosting || farm == null) return;
            if (!running && data != null && SceneManager.GetActiveScene().name == "StartingScene")
            {
                var initial = native.Import(Me, data);
                initial.players[Me].personal[Native.bodyParts] = native.Capture(Native.bodyParts);
                initial.id = farm.id;
                initial.seed = worldSeed;
                initial.rules = farm.rules;
                farm = initial;
                adoptions = initial.adoptions;
                farm.CountAwards();
                ground.visible = farm.drops;
            }
            if (!running && data == null) return;
            if (running)
            {
                native.Locate(hero, area);
                native.LocateAnimals();
                Scan(true);
                farmClock.Capture();
            }
            farm.players[Me].lastVisit = native.Clock.days;
            farm.delays = routes.Snapshot();
            Store(newDay);
            nextSave = Now + autosaveSeconds;
        }

        Farm evening; // how the farm was when everyone went to bed

        void KeepEvening()
        {
            if (evening != null) return;
            Save();
            evening = farm.Freeze();
        }

        // A quit during the report needs to load the previous evening.
        void Store(bool newDay = false)
        {
            if (newDay) evening = null;
            if (evening != null) evening.banned = farm.banned;
            saves.Queue(evening ?? farm, newDay);
        }

        void Ping()
        {
            pulse = Now + pingSeconds;
            if (Hosting)
            {
                Broadcast(new Parcel { op = "ping" });
                foreach (var who in arrivals.Keys) Send(who, new Parcel { op = "ping" });
            }
            else Send(link.Owner, new Parcel { op = "ping", token = token });
        }

        // The game updates jobs and animals during loading.
        void KeepLoaded()
        {
            var me = farm.players[Me];
            foreach (int i in native.scanOrder)
            {
                if (Rows.Of(i).local) continue;
                string json = native.last[i];
                if (native.personal.Contains(i))
                {
                    me.personal[i] = json;
                    continue;
                }
                if (native.npc.Contains(i))
                {
                    me.relationships[i] = Native.Split(json, true);
                    json = Native.Split(json, false);
                }
                if (farm.shared[i] != json) farm.Set(i, json);
            }
        }

        void StartPlaying()
        {
            strays = new Strays(Wild, Me);
            running = true;
            orders.checkSpace = true; // we may have left before making room
            KnowNews();
            if (Hosting)
            {
                native.StartHomes();
                Vegetation.Grow(native);
            }
            plugin.pickups.Enter(native);
            native.Baseline();
            native.Adoptions();
            if (Hosting) KeepLoaded();
            LastDate.Check(native.Person);
            personalDay = native.Clock.days;
            InitFamily();
            if (missedMorning) NewDay();
            if (adoptions != null) ShowAdoptions(adoptions);
            // Town checks this before the guest's flags kick in.
            if (!Hosting && !timeline)
            {
                var scenes = SceneLookup.One<TimelineController>();
                if (scenes) scenes.StartTownRepairCompletion();
            }
            if (Hosting)
            {
                RecoverWalks();
                if (clock && clock.time == 0 && native.Clock.time > 0) { clock.time = native.Clock.time; clock.days = native.Clock.days; }
                farm.delays = routes.Snapshot();
                Store();
            }
            if (pauseOnArrival) Pause(true);
            nextSave = Now + autosaveSeconds;
            if (!Hosting && plugin.rejoin.Waiting) { plugin.rejoin.Joined(); return; }
            var welcome = farm?.recovered == null ? "Connected to " + people[link.Owner].name + "'s farm." :
                "The last save was damaged. This is the one from " + farm.recovered + ".";
            if (Offline && farm.recovered == null) welcome = Title + " (offline)";
            if (newFarmer && !Homes.Settled)
                welcome += Homes.HasVacancy ? "\nVisit a vacant cottage on The Green to move in." :
                    "\nAll seven cottages are taken. You can stay at the farmhouse.";
            if (Unclaimed().Any()) welcome += "\nCheck the farm mailbox for lost items.";
            plugin.Note(welcome);
        }

        void ApplyWaiting()
        {
            for (int left = waiting.Count; left > 0; left--) Client(waiting.Dequeue(), true);
        }

        bool LobbyReady()
        {
            if (link == null || closed || disconnected) return false;
            if (string.IsNullOrEmpty(link.Owner))
            {
                if (Now - opened > lobbySeconds) plugin.Fail("Steam didn't answer. Try again.", visiting);
                return false;
            }
            if (!Hosting || farm != null) return true;

            // Keep guests connected during character creation.
            link.Poll(Receive);
            if (Now >= pulse) Ping();
            return false;
        }

        bool CheckConnection(bool arriving)
        {
            if (arriving) return true;

            // A slow load can leave the answer in the queue.
            if (pending && Now - requestTime > slowAnswerSeconds && !waiting.Any(m => m.op == "answer"))
            {
                if (Now - requestTime > silenceSeconds)
                {
                    plugin.Fail("The host didn't confirm your last action.", true);
                    return false;
                }
                const string slow = "Waiting for the host...";
                if (plugin.notice != slow) plugin.Note(slow);
            }

            if (Hosting) return true;
            if (Now - lastHost > silenceSeconds && !plugin.Creating)
            {
                plugin.Fail(started || WaitingToJoin ? "Lost connection to the host." : "The host didn't answer. Try again.", true);
                return false;
            }
            if (running && !pending && Now - lastHost > slowAnswerSeconds && plugin.notice == null)
                plugin.Note("The connection is weak. Trying to reach the host...");
            return true;
        }

        void TickClock()
        {
            if (Now < nextClock) return;
            nextClock = Now + clockSeconds;
            if (!Hosting) return;

            farmClock.Send();
            CheckRules();
            var absent = people.Where(p => p.Key != Me && Now - p.Value.heard > silenceSeconds);
            foreach (string id in absent.Select(p => p.Key).ToArray()) Drop(id, disconnectNotice);
        }

        internal void Update()
        {
            Advance();
            steps.Share();
        }

        void Advance()
        {
            if (!LobbyReady()) return;
            if (Hosting && running && hero && people.Count > 1 && hero.playerMoney.initialValue != lastBalance)
                Scan(true);

            bool arriving = Arriving();
            if (!arriving) link.Poll(Receive);
            if (closed || disconnected) return;
            DropLost();
            if (closed || disconnected) return;
            if (leavingFarm)
            {
                ApplyWaiting();
                FinishExit();
                return;
            }

            if (Hosting && running)
            {
                if (!paused) partners.Tick(Unpaused);
                TickDescents();
                TickLost();
            }
            if (started && Now >= pulse) Ping();
            if (!CheckConnection(arriving)) return;
            if (!started)
            {
                if (greeting != null && !WaitingToJoin && !plugin.Creating && Now >= pulse) Greet();
                return;
            }
            if (!SceneReady()) return;
            ApplyWaiting();
            if (closed || disconnected) return;

            CheckBell();
            CheckScene();
            UpdateTalk();
            CheckMorningNews();
            CheckChildren();
            CheckFamily();
            if (area == "MainScene")
            {
                Street.Tick(this);
                Mailboxes.Tick();
            }
            CheckMail();
            UpdateCeremony();
            if (!Watching && (Now >= nextStep || steps.Stopped))
            {
                nextStep = Now + stepSeconds;
                steps.Send();
            }
            TickClock();

            if (Hosting) CheckFade();
            if (arrivals.Count > 0 && !ChangingDay) AdmitWaiting();
            if (Hosting && startingDay && !skipping) CheckDayStarted();
            YieldArea();
            CheckMuseum();
            ShareNews();
            if (Hosting)
            {
                CheckGoals();
                PayAwards();
            }
            TickJobs();
            chestAccess.Check();
            forage.Check();
            orders.CheckBag();
            CheckLeads();
            if (InBed) CheckBed();
            else if (skipping || WaitingForMorning && !ReadingSummary && !newborns.Naming) KeepControlsOff();
            newborns.Check();
            if (readyVote != null && !pending) SendReady();
            if (Hosting && morningRequested) CheckMorning();
            receipts.Check();
            FollowGroup();

            if (paused) return;
            if (Now >= nextScan && !pending && !skipping)
            {
                nextScan = Now + scanSeconds;
                Scan(false);
            }
            if (Hosting && !startingDay && Now >= nextSave) Save();
            if (Watching) return;
            UpdateActors();
        }

        void UpdateActors()
        {
            if (Now >= nextActors)
            {
                nextActors = Now + actorSeconds;
                Simulate();
            }
            if (simulation == Me && people.Count > 1 && Now >= nextHerd)
            {
                nextHerd = Now + herdSeconds;
                SendAnimals();
            }
            if (Now >= nextRoster)
            {
                nextRoster = Now + appearanceSeconds;
                Appearance();
            }
            if (simulation != Me || leaders.Count != 0) local.Align(View.Here(hero.transform.position), Now);
            local.WalkTown(Now);
            geese.Move();
            avatars.Draw(this);
            visitingKids.Draw(avatars);
            ground.Draw(this, hero);
        }

        void SaveOnExit()
        {
            if (Hosting && farm != null)
            {
                try
                {
                    if (wiped) Store();
                    else
                    {
                        ReturnAllAnimals();
                        Save();
                    }
                }
                finally { Broadcast(new Parcel { op = "bye", name = "The host closed the farm." }); }
            }
            else if (!exitSent && !exitConfirmed && !disconnected && link != null && token != null)
            {
                if (running && !pending && !wiped)
                {
                    native.Locate(hero, area);
                    Scan(true);
                }
                AskHost(new Parcel { op = "leave" });
            }
        }

        void ClearScene()
        {
            UnityEngine.Application.runInBackground = plugin.background;
            LeaveBed();
            EndMorning();
            Pause(false);
            ClearInterruption();
            audience.Clear();
            avatars.Clear();
            ground.Clear();
            local.Clear();
        }

        void ReleaseSlot()
        {
            try { WardrobeApi.Leave(); }
            finally
            {
                plugin.pickups.Leave();
                if (native.game) native.game.account.removeExistingAccount(Native.slot);
            }
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            try
            {
                try
                {
                    Mailboxes.Clear();
                    CloseFamily();
                    Street.Clear();
                }
                catch (Exception e) { plugin.Warn("Leaving the Green", e); }
                SaveOnExit();
            }
            finally
            {
                try { ClearScene(); }
                catch (Exception e) { plugin.Warn("Closing the farm", e); }
                try { ReleaseSlot(); }
                finally { link?.Dispose(); }
            }
        }
    }
}
