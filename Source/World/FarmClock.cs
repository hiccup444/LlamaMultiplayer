using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class FarmClock
    {
        readonly Session session;
        CurTime Calendar => session.native.Clock;
        Color? lastSky;
        int skyDay;
        bool tintDue;

        internal FarmClock(Session session) { this.session = session; }

        void Read()
        {
            var clock = session.clock;
            if (!clock || clock.time == 0 && Calendar.time != 0) return;
            Calendar.time = clock.time;
            Calendar.days = clock.days;
        }

        internal void Capture()
        {
            Read();
            session.farm.shared[Native.clock] = session.native.Capture(Native.clock);
        }

        CanvasFilter Sky()
        {
            var clock = session.clock;
            var events = clock && clock.EventController ? clock.EventController.GetComponent<EventController>() : null;
            return events ? events.canvasFilter : null;
        }

        internal void Send()
        {
            Read();
            var now = Calendar;
            // rain keeps yesterday's tint, even if the host is indoors
            var sky = Sky();
            if (sky && sky.filter)
            {
                lastSky = sky.filter.color;
                skyDay = now.days;
            }
            if (session.people.Count < 2) return;

            // Scripts and imported saves can override the forecast.
            int weather = now.weather == Seeds.Weather(session.worldSeed, now.days) ? 0 : 1 + (int)now.weather;
            var update = new Parcel { op = "clock", count = now.days, time = now.time, pose = weather };
            if (now.weather == WeatherState.rain && lastSky.HasValue && skyDay == now.days)
                update.rainTint = "#" + ColorUtility.ToHtmlStringRGBA(lastSky.Value);
            session.Broadcast(update);
        }

        [FromHost("clock", needsFarm: true)]
        void SetTime(Parcel update)
        {
            if (session.skipping) return;
            var now = Calendar;
            int day = now.days;
            var weather = now.weather;
            now.time = update.time;
            if (update.count != day) now.UpdateDays(update.count);
            now.weather = update.pose == 0 ? Seeds.Weather(session.worldSeed, update.count) : (WeatherState)(update.pose - 1);

            var clock = session.clock;
            if (clock)
            {
                clock.days = now.days;
                clock.time = update.time;
            }
            session.CheckDate();
            tintDue |= weather != now.weather || day != now.days;
            if (!session.startingDay)
            {
                if (tintDue) Tint();
                if (update.rainTint != null && ColorUtility.TryParseHtmlString(update.rainTint, out var tint))
                {
                    var sky = Sky();
                    if (sky && sky.filter) sky.filter.color = tint;
                }
            }
            if (weather != now.weather) Object.FindFirstObjectByType<WeatherController>()?.updateWeather();
        }

        internal void Tint()
        {
            var sky = Sky();
            if (!sky) return;
            tintDue = false;
            var now = Calendar;
            if (now.curEvent != null && sky.eventColors.ContainsKey(now.curEvent.eventName))
                sky.StartEventFilter(now.curEvent.eventName);
            else if (now.weather == WeatherState.sun) sky.StartSeasonFilter(now.season);
            else sky.StartWeatherFilter(now.weather);
        }
    }

    internal sealed partial class Session
    {
        float previousScale = 1;
        float pausedAt, stopped;
        // Vows and invitations wait while the farm is paused.
        internal float Unpaused => (paused ? pausedAt : Now) - stopped;

        float? menuSpeed;
        internal bool WorldPaused => paused || menuSpeed.HasValue;

        internal void PauseForMenu(bool open)
        {
            if (!Offline) return;
            if (open)
            {
                if (!running || InBed || ChangingDay || Watching || paused) return;
                menuSpeed = Time.timeScale;
                Time.timeScale = 0;
            }
            else
            {
                if (!menuSpeed.HasValue) return;
                // Settings may already have paused the game before F7.
                if (!paused) Time.timeScale = menuSpeed.Value;
                menuSpeed = null;
            }
            if (clock) clock.RefreshClockText();
        }

        bool pauseOnArrival;
        internal void Pause(bool state)
        {
            // The loading screen needs game time to bring the farmer in.
            if (!running)
            {
                pauseOnArrival = state;
                return;
            }
            if (paused == state) return;
            if (state) pausedAt = Now;
            else
            {
                stopped += Now - pausedAt;
                if (Watching) plugin.ui.Hide();
            }
            if (state) previousScale = menuSpeed > 0 ? menuSpeed.Value : Time.timeScale > 0 ? Time.timeScale : 1;
            Time.timeScale = state || Offline && GameMenu && GameMenu.open ? 0 : previousScale;
            paused = state;
            if (!state) routes.Renew();
            if (clock) clock.RefreshClockText();
            if (Hosting) Roster();
        }
    }

    [HarmonyPatch(typeof(TimeController), "UpdateLogic")]
    static class TimeFlow
    {
        const int secondsPerDay = 24 * 60 * 60;

        static void Prefix(TimeController __instance, bool overRideTime, out (float speed, bool frozen)? __state)
        {
            var session = Plugin.Current;
            __state = null;
            if (session == null || !session.running || overRideTime) return;
            bool frozen = __instance.freezeClock;
            // minigames and adoptions freeze the clock in singleplayer
            bool shared = session.Hosting && session.people.Count > 1 && !session.paused && !session.ChangingDay;
            if (frozen && !shared) return;
            if (frozen)
            {
                __state = (__instance.timeScale, true);
                __instance.freezeClock = false;
            }
            if (session.Hosting && session.HoldMidnight(__instance))
            {
                __state = (__instance.timeScale, frozen);
                __instance.timeScale = 0;
                return;
            }
            if (!session.Hosting || session.WorldPaused || session.ChangingDay)
            {
                // freezeClock also puts "Paused" on the HUD
                __state = (__instance.timeScale, false);
                __instance.timeScale = 0;
                __instance.freezeClock = session.WorldPaused;
                return;
            }
            // Offline, let the game pause for its own menus.
            if (session.Offline) return;
            var canvas = __instance.canvasController;
            bool inMenu = canvas && canvas.isActiveAndEnabled && canvas.open;
            bool picking = session.hero && session.hero.isActiveAndEnabled && session.hero.pickMenu;
            if (inMenu || picking || session.Watching && Time.timeScale == 0)
                __instance.time = System.Math.Min(secondsPerDay, __instance.time + Time.unscaledDeltaTime * __instance.timeScale);
        }
        static void Finalizer(TimeController __instance, (float speed, bool frozen)? __state)
        {
            if (!__state.HasValue || !__instance) return;
            __instance.timeScale = __state.Value.speed;
            __instance.freezeClock = __state.Value.frozen;
        }
    }

    [HarmonyPatch(typeof(CustomMonoBehaviour), "UnPauseGame")]
    static class SessionPause
    {
        static bool Prefix() => Plugin.Current?.WorldPaused != true;
    }

    [HarmonyPatch(typeof(TimeController), "SetClockText")]
    static class ClockLabel
    {
        static void Postfix(TimeController __instance, TMPro.TextMeshProUGUI ___text)
        {
            var session = Plugin.Current;
            if (session == null || !session.running || !___text) return;
            var suffix = WishUponALlama.Localization.Loc.Get("time.paused_suffix");
            if (string.IsNullOrEmpty(suffix)) return;
            string date = __instance.dateString;
            bool paused = session.WorldPaused || __instance.freezeClock && session.people.Count < 2;
            if (session.Offline && !paused) return;
            if (string.IsNullOrEmpty(date) || date.EndsWith(suffix, System.StringComparison.Ordinal) == paused) return;
            ___text.text = __instance.dateString = paused ? date + suffix : date.Substring(0, date.Length - suffix.Length);
        }
    }
}
