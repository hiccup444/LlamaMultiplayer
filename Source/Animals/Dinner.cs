using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        // The herd is home as soon as the bell rings. Only the walk in takes a while.
        sealed class Dinner
        {
            internal string caller;
            internal HashSet<int> waiting;
        }

        readonly Dictionary<string,Dinner> dinners=new Dictionary<string,Dinner>();

        internal bool ComingHome(Animal animal) => dinners.Count>0 && animal.scene!=null &&
            dinners.TryGetValue(animal.scene,out var bell) && bell.caller!=Me && bell.waiting.Contains(animal.id);

        internal void Ring(string barn,int[] ids)
        {
            if(ids.Length>0)AskHost(new Parcel{op="bell",area=barn,nearby=ids});
        }

        internal void AtDoor(int id) => AskHost(new Parcel{op="bell",area=area,count=id});

        [FromGuest("bell")]
        void Bell(string who,Parcel m)
        {
            if(m.area==null || people[who].area!=m.area || !m.area.StartsWith("Barn#"))return;
            if(m.nearby!=null)
            {
                if(m.nearby.Length==0){FinishDinner(m.area,who);return;}
                if(dinners.ContainsKey(m.area))return;
            }
            else if(!dinners.TryGetValue(m.area,out var bell) || bell.caller!=who)return;
            var update=new Parcel{op="bell",area=m.area,key=who,nearby=m.nearby,count=m.count};
            Broadcast(update,who);
            ShowBell(update);
        }

        void FinishDinner(string barn,string who)
        {
            if(barn==null || !dinners.TryGetValue(barn,out var bell) || bell.caller!=who)return;
            var done=new Parcel{op="bell",area=barn,key=who,nearby=new int[0]};
            Broadcast(done,who);
            ShowBell(done);
        }

        void MissedBell(string who)
        {
            foreach(var pair in dinners)
                Send(who,new Parcel{op="bell",area=pair.Key,key=pair.Value.caller,nearby=pair.Value.waiting.ToArray()});
        }

        [FromHost("bell")]
        void ShowBell(Parcel m)
        {
            if(m.nearby!=null && m.nearby.Length>0)
                dinners[m.area]=new Dinner{caller=m.key,waiting=new HashSet<int>(m.nearby)};
            else if(dinners.TryGetValue(m.area,out var bell))
            {
                if(m.nearby==null)bell.waiting.Remove(m.count);
                if(m.nearby!=null || bell.waiting.Count==0)dinners.Remove(m.area);
            }
            if(m.key==Me)return;
            if(m.area==area && m.nearby!=null && m.nearby.Length>0)
            {
                var door=SceneLookup.One<DinnerBell>();
                // Our own ring could arrive after theirs has already finished.
                if(door && BarnDoor.StandDown(door))AskHost(new Parcel{op="bell",area=area,nearby=new int[0]});
            }
            if(m.area==area || SceneTransition.transitionInProgress)bellDue=true;
        }

        // Several animals can come in while the screen is fading.
        bool bellDue;
        void CheckBell()
        {
            if(!bellDue || SceneTransition.transitionInProgress)return;
            bellDue=false;
            if(area==null || !area.StartsWith("Barn#"))return;
            var door=SceneLookup.One<DinnerBell>();
            if(!door || string.IsNullOrEmpty(doorFlag(door)))return;
            Door(door,area);
            Herd.Refresh(Pets,area);
        }

        static readonly AccessTools.FieldRef<DinnerBell,string> doorFlag=AccessTools.FieldRefAccess<DinnerBell,string>("openStatusId");

        void Door(DinnerBell door,string barn)
        {
            var flags=(ObjectRetrievalStatuses)native.game.objects[Native.flags];
            door.animalCollision.SetActive(!dinners.ContainsKey(barn) && flags.GetStatus(doorFlag(door)));
        }

        [HarmonyPatch(typeof(DinnerBell),"confirm")]
        static class AlreadyComing
        {
            static bool Prefix(DinnerBell __instance)
            {
                var s=Plugin.Current;
                if(s?.area==null || !s.dinners.ContainsKey(s.area))return true;
                __instance.cancel();
                if(s.GameMenu)s.GameMenu.initiateNotification(WishUponALlama.Localization.Loc.Get("ui.calling_home"));
                return false;
            }
        }

        [HarmonyPatch(typeof(DinnerBell),"Start")]
        static class WalkIn
        {
            static void Postfix(DinnerBell __instance,SceneController ___sceneController)
            {
                var s=Plugin.Current;
                if(s==null || s.dinners.Count==0)return;
                string barn=___sceneController.ActiveSceneVirtualName();
                if(s.dinners.ContainsKey(barn))s.Door(__instance,barn);
            }
        }
    }
}
