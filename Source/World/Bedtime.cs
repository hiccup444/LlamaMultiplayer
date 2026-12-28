using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Keep the game's sleep prompt, including the daytime default of No.
    [HarmonyPatch(typeof(Bed),"Sleep")]
    static class Sleep
    {
        static bool Prefix(Bed __instance,ref IEnumerator __result)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return true;
            __result=s.WaitInBed(__instance);
            return false;
        }
    }

    internal sealed partial class Session
    {
        Bed bed;
        long bedRequest;
        internal bool InBed => !ReferenceEquals(bed,null);

        void CheckBed()
        {
            if(!bed || Watching){GetUp();return;}
            KeepControlsOff();
        }

        internal IEnumerator WaitInBed(Bed spot)
        {
            yield return null;
            if(!spot)yield break;
            spot.curCoroutine=null;
            if(closed || InBed || !hero || !clock || Watching || ChangingDay || leavingFarm)yield break;
            if(paused){plugin.Note("Resume the farm first.");yield break;}
            bed=spot;
            hero.StandUpFromSeat();
            hero.transform.position=(Vector3)((Vector2)spot.transform.position+spot.wakeOffset);
            hero.canMove=false;
            hero.DisableMovement();
            heldControls=Controls();
            SetReady(true,Today);
        }

        internal void GetUp()
        {
            if(!InBed)return;
            LeaveBed();
            SetReady(false,Today);
        }

        void LeaveBed(float? hour=null)
        {
            readyVote=null;
            if(ReferenceEquals(bed,null))return;
            bed=null;
            plugin.ui.CloseBed();
            heldControls=null;
            if(!hero)return;
            hero.canMove=true;
            hero.EnableMovement();
            // Sleep restores energy. Don't give it out for getting back up.
            if(hour.HasValue)hero.Sleep(hour.Value);
        }

        const float lastSecond=86399;
        const float longestScene=120; // seconds
        float heldSince;

        // Let people finish a scene before the day ends. A small game can't change days, so it always waits.
        internal bool HoldMidnight(TimeController time)
        {
            if(time.time+Time.unscaledDeltaTime*time.timeScale<lastSecond){heldSince=0;return false;}
            if(!Watching && ClosingMenus()){time.time=lastSecond;return true;}
            if(people.Count<2)return false;
            bool playing=InSmallGame;
            if(!playing && !people.Values.Any(p=>p.watching))return false;
            if(heldSince==0)heldSince=Now;
            if(!playing && Now-heldSince>longestScene)return false;
            time.time=lastSecond;
            return true;
        }

        internal void Midnight()
        {
            if(!Hosting || !running || ChangingDay || leavingFarm)return;
            clock.time=Mathf.Min(clock.time,lastSecond);
            KeepEvening();
            foreach(var p in people.Values)p.ready=false;
            LeaveBed(clock.Hours);
            if(GameMenu && GameMenu.open)PayQuietly();
            startingDay=true;
            StartRollCall();
            Roster();
        }
    }

    [HarmonyPatch(typeof(TimeController),"NextDay")]
    static class Midnight
    {
        static void Prefix(bool fastForward)
        {
            if(!fastForward)Plugin.Current?.Midnight();
        }
    }

    internal sealed partial class CoopMenu
    {
        int sleepers=-1, farmers;

        internal void CloseBed()
        {
            if(sleepers<0)return;
            sleepers=-1;
            Hide();
        }

        bool BedNotice(Session s)
        {
            if(s==null || !s.InBed){CloseBed();return false;}
            int count=s.people.Values.Count(p=>p.ready);
            if(!surface || count!=sleepers || farmers!=s.people.Count)
            {
                sleepers=count;
                farmers=s.people.Count;
                Begin(count+" of "+farmers+" in bed",s.GetUp);
                Option("Get up",s.GetUp);
                Show();
                return true;
            }
            if (BackKey() || ChooseKey()) s.GetUp();
            return true;
        }
    }
}
