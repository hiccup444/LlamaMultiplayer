using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const float findFarmerSeconds = 2; // some scenes have no farmer
        const float retrySeconds = .5f;
        float sceneSince, nextRetry;
        int currentScene = -1;
        SceneController scene;

        readonly Routes routes = new Routes();
        internal Routes Routes => routes;

        // PlayerMovement doesn't always have the canvas wired up in the forest.
        CanvasController sceneMenu;
        internal CanvasController GameMenu
        {
            get
            {
                if (sceneMenu) return sceneMenu;
                if (clock && clock.canvasController) return sceneMenu = clock.canvasController;
                if (hero && hero.canvasController) return sceneMenu = hero.canvasController;
                if (hero && hero.CanvasController) sceneMenu = hero.CanvasController.GetComponent<CanvasController>();
                return sceneMenu;
            }
        }

        internal bool FreeToMove()
        {
            if (InBed || plugin.ui.open || plugin.ui.Typing || !hero || Watching || paused || startingDay || skipping ||
                SceneTransition.transitionInProgress || hero.pickMenu || global::Log.SequenceActive) return false;
            var menu = GameMenu;
            return !menu || !(menu.open || (menu.confirmation && menu.confirmation.activeInHierarchy) ||
                (menu.notification && menu.notification.activeInHierarchy));
        }

        bool PrivateGame(string where) => where == "MoonCakeGame" || where == "Mini" && scene && scene.miniGameStatus &&
            scene.miniGameStatus.game != MiniGame.Wedding && scene.miniGameStatus.game != MiniGame.Date;

        static bool Loading(string name) => name == "MainMenu" || name == "Load" || name == "StartingScene";

        // The scene can load a few frames before the farmer does.
        bool Arriving()
        {
            if (!running || leavingFarm) return false;
            var level = SceneManager.GetActiveScene();
            if (Loading(level.name)) return false;
            return level.handle != currentScene || !hero && Now - sceneSince < findFarmerSeconds;
        }

        void LeaveScene()
        {
            Mailboxes.Clear();
            visitingKids.Clear();
            Street.Clear();
            FinishTalk();
            hero = null;
            scene = null;
            clock = null;
            sceneMenu = null;
            area = null;
            simulation = null;
            avatars.Clear();
            ground.Clear();
            local.Clear();
            forage.Clear();
            nextRetry = 0;
            sceneSince = Now;
        }

        void FindFarmer()
        {
            nextRetry = Now + retrySeconds;
            hero = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            scene = UnityEngine.Object.FindFirstObjectByType<SceneController>();
            clock = UnityEngine.Object.FindFirstObjectByType<TimeController>();
            if (hero && !GameMenu) sceneMenu = UnityEngine.Object.FindFirstObjectByType<CanvasController>();
            if (hero) LocalArea.Prepare();
            if (hero && !running) StartPlaying();
        }

        bool SceneReady()
        {
            var level = SceneManager.GetActiveScene();
            if (level.handle != currentScene)
            {
                if (running && level.name == "MainMenu")
                {
                    // the title screen already cleared the farm
                    wiped = true;
                    plugin.End(false);
                    return false;
                }
                LeaveScene();
                currentScene = level.handle;
            }
            if (Loading(level.name)) return false;
            if (!hero && Now > nextRetry) FindFarmer();
            if (!hero || !running || !people.ContainsKey(Me)) return false;
            string where = scene ? scene.ActiveSceneVirtualName() : level.name;
            if (PrivateGame(where)) where += "#" + (where == "Mini" ? scene.miniGameStatus.game + "." : "") + Me;
            if (where == "Forest")
            {
                if (maze == null)
                {
                    ApplyWaiting();
                    return false;
                }
                where = maze;
            }
            if (area != where)
            {
                if (clock && clock.time == 0 && native.Clock.time > 0)
                {
                    clock.time = native.Clock.time;
                    clock.days = native.Clock.days;
                }
                Travel(where);
            }
            return true;
        }

        bool arrived;
        internal void Travel(string next)
        {
            if (!next.StartsWith("Forest#", StringComparison.Ordinal) && next != "GeeseMiniGame")
            {
                maze = null;
                strays.Enter(null);
            }
            FinishTalk();
            Watching = false;
            area = next;
            arrived = true;
            settleStrays = true;
            asking = befriending = 0;
            simulation = null;
            epoch = 0;
            waitingKids.Clear();
            local.Clear();
            geese.LeaveFloor();
            ResetWalks();
            switches.ShowAll();
            steps.Enter(area);
        }

        [FromGuest("enter")]
        void Enter(string who, Parcel packet)
        {
            if (string.IsNullOrEmpty(packet.area) || packet.area.Length > 128) return;
            var person = people[who];
            string from = person.area;
            if (from != null) LeaveRoom(from, who);
            ForgetTaming(who);
            forage.Arriving(who, packet.area);
            person.speaking = -1;
            person.Arrive(packet.area, packet.seq, packet.count);
            viewers.Remove(who);
            person.watching = false;
            VisitMaze(who, from, person.area);
            rooms.Enter(person.area, who);
            Handoff(person.area);
            Roster();
            if (who != Me) Send(who, new Parcel { op = "routes", data = routes.Snapshot() });
        }
        internal bool Runs(string who, string room, long turn) => rooms.Owns(room, who, turn);

        // leave the animals with someone still in the area
        void LeaveRoom(string name, string who)
        {
            FinishDinner(name, who);
            rooms.Leave(name, who);
            if (routes.Release(who, native.Clock)) Broadcast(new Parcel { op = "routes", data = routes.Snapshot() });
            if (name != null) Handoff(name);
        }

        void Handoff(string name)
        {
            var update = rooms.Handoff(name);
            if (name == area) SetArea(update);
            Broadcast(update, onlyArea: name);
        }

        [FromHost("area")]
        void SetArea(Parcel update)
        {
            if (area != update.area || update.epoch < epoch) return;
            steps.Repeat();
            // a new visitor can leave the same player in charge
            if (epoch != update.epoch)
            {
                ResetWalks();
                epoch = update.epoch;
                simulation = update.key;
                lastFrame = 0;
                viewers.Clear();
                local.ReleaseAnimals();
                LetKidsGo(true);
                previousTown.Clear();
                local.pace.Clear();
                fullTown = 0;
                townReceived = 0;
            }
            local.Refresh();
        }

        void Appearance()
        {
            string look = Closet.Look(JsonUtility.ToJson(native.Person.appearance));
            if (people[Me].look == look && people[Me].female == native.Person.female) return;
            people[Me].look = look;
            people[Me].female = native.Person.female;
            if (Hosting) Roster();
            else AskHost(new Parcel { op = "look", count = people[Me].female ? 1 : 0, data = look });
        }

        void Simulate()
        {
            local.Refresh();
            CheckStrays();
            geese.Share();
            CheckHoliday();
            if (schedules && local.manager && local.manager.characterGroup)
            {
                local.manager.ApplyEffectiveSchedules();
                schedules = false;
            }
            if (Hosting && routes.Tick(native.Clock))
                Broadcast(new Parcel { op = "routes", data = routes.Snapshot() });
            routes.Reconcile(local.manager, native.Clock);
            LetKidsGo();
            routes.Enforce(area, local, simulation == Me);
            if (simulation != Me) return;
            CheckRoutes();
            TownUpdate();
        }

        [FromHost("routes")]
        void ReadRoutes(Parcel m)
        {
            routes.Read(m.data);
            Conversations();
        }
    }
}
