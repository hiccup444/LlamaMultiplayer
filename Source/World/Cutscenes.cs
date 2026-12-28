using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal CutsceneTrigger timeline;
        internal MonoBehaviour intro;
        internal AdoptionEvent adoption;
        internal bool Watching {get;private set;}

        internal void FinishAdoption()
        {
            adoption=null;
            ShowAdoptionNotices();
            if(adoptions!=null)ShowAdoptions(adoptions);
        }

        void CheckScene()
        {
            // The farmer is still on the train when the first one starts. Grandpa isn't done yet when he hands over the backpack.
            if (intro && (!intro.isActiveAndEnabled || hero.isActiveAndEnabled && !hero.blockAllActions && hero.canMove)) intro = null;
            bool watching = adoption || timeline && timeline.isActiveAndEnabled || intro ||
                area == "Mini" && scene && scene.miniGameStatus &&
                (scene.miniGameStatus.game == MiniGame.Wedding || scene.miniGameStatus.game == MiniGame.Date);
            if (Watching == watching) return;
            if (watching) FinishTalk();
            Watching = watching;
            walks.Clear();
            waitingOnRoute.Clear();
            local.Clear();
            avatars.Clear();
            ground.Clear();
            if (watching) plugin.ui.Hide();
            else
            {
                Touch(Native.movies);
                Touch(Native.flags);
                Touch(Native.acceptedJobs);
                steps.Repeat();
                steps.Send();
            }
            AskHost(new Parcel { op = "viewing", area = area, count = watching ? 1 : 0 });
        }

        [FromGuest("viewing")]
        void Viewing(string who,Parcel m)
        {
            var person=people[who];
            if(person.area!=m.area || m.area==null || person.watching==(m.count==1))return;
            person.watching=m.count==1;
            if(person.watching)
            {
                person.ready=false;
                person.speaking=-1;
                LeaveRoom(m.area,who);
            }
            else
            {
                rooms.Enter(m.area,who);
                Handoff(m.area);
            }
            Roster();
        }
    }

    [HarmonyPatch]
    static class AdoptionScene
    {
        static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AdoptionEvent),"StartAdoptionCoroutine");
            yield return AccessTools.Method(typeof(AdoptionEvent),"MuseumIntro");
        }
        static void Postfix(AdoptionEvent __instance,System.Reflection.MethodBase __originalMethod)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return;
            s.adoption=__instance;
            if(__originalMethod.Name=="StartAdoptionCoroutine")s.HoldAdoptionNotices(__instance.canvasController.alert);
        }
    }

    [HarmonyPatch]
    static class FinishAdoption
    {
        static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(AdoptionEvent),"onEnd");
            yield return AccessTools.Method(typeof(AdoptionEvent),"onEndMilestone");
        }
        static void Postfix(AdoptionEvent __instance)
        {
            var s=Plugin.Current;
            if(s!=null && s.adoption==__instance && __instance.player.canMove)s.FinishAdoption();
        }
    }

    [HarmonyPatch(typeof(CutsceneTrigger),"StartCutscene")]
    static class StartMovie
    {
        static void Postfix(CutsceneTrigger __instance,bool ___isPlaying)
        {
            var s=Plugin.Current;
            if(s!=null && ___isPlaying)s.timeline=__instance;
        }
    }

    [HarmonyPatch(typeof(TimelineController),"OnCutsceneFinished")]
    static class EndMovie
    {
        static void Postfix(Cutscene cutscene)
        {
            var s=Plugin.Current;
            if(s!=null && s.timeline && s.timeline.GetCutscene()==cutscene)s.timeline=null;
        }
    }

    // These use a fade and a coroutine instead of a timeline.
    [HarmonyPatch]
    static class StoryIntro
    {
        static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MainSceneStartingScene),"StartScene1");
            yield return AccessTools.Method(typeof(MainSceneStartingScene),"StartScene2");
            yield return AccessTools.Method(typeof(PlayerHouseStartingScene),"StartScene1");
            yield return AccessTools.Method(typeof(PlayerHouseStartingScene),"WakeUp");
            yield return AccessTools.Method(typeof(AdoptionStartingScene),"StartScene");
        }
        static void Postfix(MonoBehaviour __instance)
        {
            var s=Plugin.Current;
            if(s!=null)s.intro=__instance;
        }
    }
}
