using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class ChestAccess
    {
        readonly Session session;
        internal ChestAccess(Session session) {this.session=session;}

        StorageFurniture chestTarget;
        Storage chestMenu;
        string chestId;
        float chestDeadline;
        long chestRequest;
        bool openingChest;

        internal bool Available(string id)
        {
            foreach(var pair in session.people)
            {
                if(id==null || pair.Key==session.Me || pair.Value.chest!=id)continue;
                session.plugin.Note(pair.Value.name+" is using this chest.");
                return false;
            }
            return true;
        }

        static bool Mentions(string json,string id) => json.Contains("\""+id+"\"");

        // Someone can move or upgrade a chest before hearing that it's open.
        internal string InUse(string who,Dictionary<int,string> edits)
        {
            foreach(var pair in session.people)
            {
                if(pair.Key==who || pair.Value.chest==null)continue;
                foreach(int row in new[]{Native.decor,Native.fixtures,Native.chests})
                    if(edits.TryGetValue(row,out var edit) && Mentions(edit,pair.Value.chest))return pair.Value.name+" is using this chest.";
            }
            return null;
        }

        internal bool AskChest(StorageFurniture target,string id)
        {
            if(openingChest)return true;
            if(session.leavingFarm || chestId!=null || !Available(id))return false;
            if(!session.hero || !session.GameMenu || session.GameMenu.open)return false;
            session.Scan(true); // it may have just been put down
            chestTarget=target;
            chestId=id;
            chestDeadline=session.Now+8;
            session.AskHost(new Parcel{op="chest",key=id,area=session.area,seq=++chestRequest});
            return false;
        }

        [FromGuest("chest")]
        void OpenChest(string who,Parcel ask)
        {
            session.Scan(true);
            var player=session.people[who];
            string reason=null;
            if(player.area!=ask.area || player.chest!=null || string.IsNullOrEmpty(ask.key))
                reason="Try opening the chest again.";
            else foreach(var p in session.people.Values)
                if(p.chest==ask.key)reason=p.name+" is using this chest.";
            // They picked it up while this was on its way.
            if(reason==null && session.farm.players.Values.Any(f=>f.personal.TryGetValue(Native.bag,out var bag) && Mentions(bag,ask.key)))
                reason="Try opening the chest again.";
            if(reason==null)
            {
                player.chest=ask.key;
                session.Roster();
            }
            session.Tell(who,new Parcel{op="chestReply",seq=ask.seq,key=ask.key,name=reason,area=ask.area});
        }

        [FromHost("chestReply")]
        void ChestReply(Parcel reply)
        {
            if(reply.seq!=chestRequest || reply.key!=chestId)return;
            chestDeadline=0;
            if(reply.name!=null)
            {
                chestId=null;
                chestTarget=null;
                session.plugin.Note(reply.name);
                return;
            }
            if(!chestTarget || !session.hero || session.leavingFarm || reply.area!=session.area || SceneTransition.transitionInProgress ||
                (chestTarget.transform.position-session.hero.transform.position).sqrMagnitude>36)return;
            try
            {
                openingChest=true;
                chestTarget.OpenStorage();
                chestMenu=Object.FindFirstObjectByType<Storage>();
            }
            finally {openingChest=false;}
        }

        internal void Check()
        {
            if(chestId==null || chestMenu && chestMenu.isActiveAndEnabled || session.pending)return;
            if(chestDeadline>session.Now && chestTarget)return;
            if(session.native.last[Native.chests]!=session.native.Capture(Native.chests))
            {
                session.Scan(true);
                if(session.pending)return;
            }
            session.AskHost(new Parcel{op="shut",key=chestId});
            chestTarget=null;
            chestMenu=null;
            chestId=null;
        }

        [FromGuest("shut")]
        void ReleaseChest(string who,Parcel m)
        {
            if(!session.people.TryGetValue(who,out var player) || player.chest!=m.key)return;
            player.chest=null;
            session.Roster();
        }
    }

    [HarmonyPatch(typeof(StorageFurniture),"OpenStorage")]
    static class OpenStorage
    {
        static bool Prefix(StorageFurniture __instance)
        {
            var s=Plugin.Current;
            return s==null || !s.running || s.chestAccess.AskChest(__instance,__instance.GetComponent<global::Object>().itemInstanceId);
        }
    }

    [HarmonyPatch(typeof(global::Object),"Pickup")]
    static class MoveStorage
    {
        static bool Prefix(global::Object __instance) => !__instance.item ||
            __instance.item.prefabType!=ItemPrefabType.StorageBox || Plugin.Current?.chestAccess.Available(__instance.itemInstanceId)!=false;
    }

    [HarmonyPatch(typeof(StorageFurniture),"PayForUpgrade")]
    static class UpgradeStorage
    {
        static bool Prefix(StorageFurniture __instance)
        {
            var s=Plugin.Current;
            if(s==null)return true;
            // It may be in someone's bag by the time they answer.
            if(__instance)return s.chestAccess.Available(__instance.GetComponent<global::Object>().itemInstanceId);
            s.plugin.Note("Someone else already picked that up.");
            return false;
        }
    }
}
