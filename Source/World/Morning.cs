using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal bool skipping, startingDay;
        TimeController fading;
        int personalDay;

        void CheckMorning()
        {
            morningRequested = false;
            if (leavingFarm || skipping || !running || people.Count == 0 || !people.Values.All(p => p.ready)) return;
            // an open menu stops the fade
            if (paused || !clock || !hero || SceneTransition.transitionInProgress || GameMenu && GameMenu.open)
            {
                morningRequested = true;
                return;
            }
            KeepEvening();
            foreach (var p in people.Values) p.ready = false;
            LeaveBed(clock.Hours);
            StartRollCall();
            Morning();
            Roster();
        }
        void Morning()
        {
            if (skipping || startingDay || Hosting && !clock) return;
            startingDay = true;
            if (!Hosting) { WaitForMorning(); return; }
            skipping = true;
            fading = clock;
            // leaving the house interrupts the fade
            HoldForHost();
            if (hero)
            {
                hero.canMove = false;
                hero.DisableMovement();
            }
            clock.FastForward(() => {
                skipping = false;
                if (GameMenu && GameMenu.open) heldControls = null; else ReleaseControls();
                if (hero)
                {
                    hero.canMove = true;
                    hero.EnableMovement();
                }
                CheckDayStarted();
            });
        }

        // Something else loaded another area in the middle of the fade.
        void CheckFade()
        {
            if (!skipping || fading || !clock || !hero || SceneTransition.transitionInProgress) return;
            skipping = startingDay = false;
            Morning();
        }
        static readonly AccessTools.FieldRef<TimeController, int> morningFrame =
            AccessTools.FieldRefAccess<TimeController, int>("morningFrame");

        void CheckDayStarted()
        {
            // The fade ends before the birth prompts and overnight chores.
            if (!clock || Time.frameCount - morningFrame(clock) <= 1) return;
            FinishRollCall();
            startingDay = false;
            Vegetation.Grow(native);
            Save(newDay: true);
            farmClock.Send();
            Broadcast(new Parcel { op = "morning", name = helper });
            helper = null;
            AdmitWaiting();
            newborns.ShareNews();
        }


        internal void CheckDate()
        {
            // The report still needs yesterday's totals.
            var today = native.Clock;
            if (today.days == personalDay || reportOwed) return;
            personalDay = today.days;
            NewDay();
            schedules = true;
            if (!clock || !clock.dateController) return;
            var date = clock.dateController.GetComponent<DateController>();
            if (!date) return;

            // UpdateDays would grow the crops a second time.
            date.UpdateCurTime();
            today.birthdayCharId = today.curDate.birthdayCharId;
            if (today.date == 0) date.UpdateSeason();
            date.UpdateEvent(today.curEvent.eventName);
        }

        internal bool ChangingDay => startingDay || skipping;
        internal bool WaitingToJoin { get; private set; }
        internal bool Connecting => visiting && !started && !WaitingToJoin && !disconnected && !plugin.Creating;
        readonly Dictionary<string, (string profile, Parcel hello)> arrivals = new Dictionary<string, (string, Parcel)>();

        void AdmitWaiting()
        {
            foreach (string who in new List<string>(arrivals.Keys))
            {
                var arrival = arrivals[who];
                try { Admit(who, arrival.profile, arrival.hello); }
                catch (System.Exception e)
                {
                    plugin.Warn("Morning join", e);
                    Drop(who, "Could not join. Try again.");
                }
            }
            arrivals.Clear();
        }

        internal static InputProvider Controls() =>
            AccessTools.StaticFieldRefAccess<InputProvider>(typeof(CustomMonoBehaviour), "inputProvider");
        internal InputProvider heldControls;
        internal bool WaitingForMorning => startingDay && !Hosting;

        GameObject summary, night;
        int summaryDay = -1, reportDay;
        internal bool ReadingSummary => summary && summary.activeInHierarchy;

        void ShowSummary()
        {
            reportOwed = false;
            if (summaryDay == Today || !clock || !clock.DayUpdater || !GameMenu) return;
            if (ClosingMenus()) { reportOwed = true; return; }
            if (GameMenu.open) { PayQuietly(); return; }
            var panel = clock.DayUpdater.GetComponent<DayUpdater>();
            if (!panel || !GameMenu.openCanvas()) return;
            // updateModal also awards reputation. Only run it once, before clearDailies.
            summaryDay = Today;
            summary = panel.gameObject;
            // The game is already on the next day when it picks the gossip.
            int today = native.Clock.days;
            native.Clock.days = reportDay;
            try
            {
                if (clock.nightBackgroundImageFade)
                {
                    night = clock.nightBackgroundImageFade.gameObject;
                    night.SetActive(true);
                }
                summary.SetActive(true);
                panel.updateModal(native.Person);
                Touch(Native.player);
            }
            catch (System.Exception e)
            {
                plugin.Warn("Daily summary", e);
                panel.Close();
            }
            finally
            {
                native.Clock.days = today;
            }
        }

        internal void CheckSummary()
        {
            if (reportOwed)
            {
                ShowSummary();
                if (!reportOwed && !ReadingSummary && WaitingForMorning) GuestFinished();
                return;
            }
            if (!summary && !night || ReadingSummary) return;
            if (night) night.SetActive(false);
            summary = night = null;
            if (WaitingForMorning) GuestFinished();
        }

        void WaitForMorning()
        {
            if (plugin.ui.open) plugin.ui.Hide();
            RememberRunaways();
            ShowSummary();
            if (!ReadingSummary && !reportOwed) GuestFinished();
        }

        void HoldForHost()
        {
            var input = Controls();
            if (input == null) return;
            heldControls = input;
            KeepControlsOff();
        }

        internal void KeepControlsOff()
        {
            // The game restores input a frame or two after closing a menu.
            if (heldControls != null && heldControls._input.Player.enabled) heldControls.DisablePlayer();
        }

        [FromHost("morning", needsFarm: true)]
        void DayStarted(Parcel m)
        {
            EndMorning();
            ShowNightNews(m.name);
            newborns.ShareNews();
        }

        void EndMorning()
        {
            newborns.Close();
            FinishRollCall();
            startingDay = false;
            ReleaseControls();
        }

        void ReleaseControls()
        {
            if (heldControls != null && heldControls == Controls()) heldControls.EnablePlayer();
            heldControls = null;
        }
    }

    internal sealed partial class CoopMenu
    {
        RectTransform morning;
        TMPro.TMP_Text status;
        Button advance;
        bool joiningFarm;

        void StopJoining()
        {
            plugin.rejoin.Stop();
            plugin.End(false);
        }

        void MorningButton(string name, string label, int width, UnityEngine.Events.UnityAction action)
        {
            var rect = Box(morning, name, width, 56, -114);
            var bg = ImageAt(rect, button);
            advance = rect.gameObject.AddComponent<Button>();
            advance.targetGraphic = bg;
            advance.onClick.AddListener(action);
            Caption(rect, label, 27);
        }

        bool MorningNotice(Session session)
        {
            session?.CheckSummary();
            bool joining = session != null && (session.WaitingToJoin || session.Connecting);
            bool reading = session != null && (session.ReadingSummary || session.newborns.Naming);
            bool waiting = session != null && (session.Waiting || session.WaitingForMorning && !reading);
            if (!joining && !waiting)
            {
                if (morning)
                {
                    Object.Destroy(morning.gameObject);
                    if (!surface) Hide();
                }
                return reading;
            }

            // drop the Cancel button if joining runs straight into the report
            if (!morning || joiningFarm != joining)
            {
                if (morning) Object.Destroy(morning.gameObject);
                joiningFarm = joining;
                HoldTitle();
                morning = Canvas("Waiting for morning", true);
                ImageAt(morning, null).color = new Color(.08f, .04f, .09f, .87f);
                var panel = Box(morning, "Morning", 540, 184);
                ImageAt(panel, board).color = new Color(1, .82f, .73f);
                Caption(Box(panel, "Title", 484, 46, 40), joining ? "Joining" : "Next day", 34);
                status = Caption(Box(panel, "Status", 472, 48, -14), "", 25);
                advance = null;
            }
            string farm = joining ? (session.link as SteamLink)?.Joining : null;
            string now = session.WaitingToJoin ? "Joining when the farm is ready..." : session.Connecting ? "Connecting to the host..." :
                session.Waiting ? session.WaitingFor() : "Waiting for the host...";
            if (farm != null) now = farm + "\n" + now;
            now = Language.Say(now);
            if (status.text != now) status.text = now;
            if (joining)
            {
                if (!advance) MorningButton("Cancel", "Cancel", 300, StopJoining);
                else if (BackKey()) StopJoining();
            }
            else if (session.CanForce)
            {
                if (!advance)
                {
                    MorningButton("Advance", "Force next day", 360, session.ForceMorning);
                    advance.image.color = new Color(1, .86f, .53f);
                }
                else if (ChooseKey()) session.ForceMorning();
            }
            return true;
        }
    }
}
