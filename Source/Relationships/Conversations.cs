using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        GenericCharacter talkingTo;
        MethodBase waitingToTalk;
        int talkingId=-1;
        long conversation;
        float talkUntil;
        const float gameToWords=1; // seconds from the end of a handheld game to what they say about it
        static readonly AccessTools.FieldRef<HandheldVersusGame> handheld=AccessTools.StaticFieldRefAccess<HandheldVersusGame>(AccessTools.Field(typeof(HandheldVersusGame),"active"));
        static readonly AccessTools.FieldRef<HandheldVersusGame,GenericCharacter> opponent=AccessTools.FieldRefAccess<HandheldVersusGame,GenericCharacter>("challenger");

        internal bool PersonalScene => Watching || timeline || intro || area!=null && (area=="Mini" || area.StartsWith("Mini#"));

        internal bool Talk(GenericCharacter actor,MethodBase action)
        {
            if(!running || !hero || area==null || PersonalScene || !actor || !actor.info ||
                actor.info is ChildrenInfo || !native.Known(actor.info.id))return true;
            if(talkingId>=0)return actor==talkingTo && waitingToTalk==null;
            if(paused || SceneTransition.transitionInProgress || actor.DialogueManager && actor.DialogueManager.activeInHierarchy)return false;

            if(actor.onStairs)
            {
                plugin.Note("They're busy right now.");
                return false;
            }

            if(routes.Stop(actor.info.id,out var stop) && !stop.walking && stop.by!=Me &&
                people.TryGetValue(stop.by,out var other))
            {
                plugin.Note(other.name+" is already talking to them.");
                return false;
            }
            // The chat can reach the farm before the step through a sign.
            var pos=actor.transform.position;
            if(((Vector2)(pos-hero.transform.position)).sqrMagnitude>36)
            {
                plugin.Note("Move closer and try again.");
                return false;
            }
            talkingTo=actor;
            talkingId=actor.info.id;
            var ask=new Parcel{op="chat",count=talkingId,area=area,seq=++conversation,x=pos.x,y=pos.y};
            talkUntil=Now+8;
            if(Hosting)
            {
                string reason=Reserve(Me,ask);
                if(reason!=null){ForgetTalk();plugin.Note(reason);return false;}
                talkUntil=Now+.2f;
                return true;
            }
            waitingToTalk=action;
            AskHost(ask);
            return false;
        }

        [FromGuest("chat")]
        void AskToTalk(string who,Parcel m)
        {
            string reason=Reserve(who,m);
            Send(who,new Parcel{op="chatReply",seq=m.seq,area=m.area,name=reason});
        }

        internal string Reserve(string who,Parcel ask)
        {
            var speaker=people[who];
            if (speaker.watching || speaker.area == null || speaker.area != ask.area ||
                !native.Known(ask.count) || !Areas.ValidPoint(ask.x, ask.y))
                return "Move closer and try again.";
            foreach(var p in people.Values)
                if(p.speaking==ask.count)return p.name+" is already talking to them.";
            if(speaker.speaking>=0 || !routes.Talk(who,ask.area,ask.count,ask.x,ask.y,native.Clock))
                return "They're busy right now.";
            speaker.speaking=ask.count;
            speaker.chat=ask.seq;
            Conversations();
            Broadcast(new Parcel{op="routes",data=routes.Snapshot()});
            return null;
        }

        [FromHost("chatReply")]
        void AnswerTalk(Parcel reply)
        {
            if(waitingToTalk==null || reply.seq!=conversation)return;
            if(reply.name!=null){ForgetTalk();plugin.Note(reply.name);return;}
            if(!talkingTo || !talkingTo.isActiveAndEnabled || !hero || area!=reply.area || PersonalScene ||
                talkingTo.onStairs || !FreeToMove() ||
                ((Vector2)(talkingTo.transform.position-hero.transform.position)).sqrMagnitude>16)
            {
                FinishTalk();
                return;
            }
            // Re-enter the game's interaction once, before it awards points.
            var action=waitingToTalk;
            waitingToTalk=null;
            talkUntil=Now+.2f;
            action.Invoke(talkingTo,null);
        }

        void ForgetTalk()
        {
            talkingId=-1;
            waitingToTalk=null;
            talkingTo=null;
        }

        void FinishTalk()
        {
            if(talkingId<0)return;
            ForgetTalk();
            AskHost(new Parcel{op="endChat",seq=conversation});
        }

        [FromGuest("endChat")]
        internal void ReleaseTalk(string who,Parcel m)
        {
            var player=people[who];
            if(player.chat!=m.seq || player.speaking<0)return;
            player.speaking=-1;
            if(routes.Release(who,native.Clock,false))
            {
                Conversations();
                Broadcast(new Parcel{op="routes",data=routes.Snapshot()});
            }
        }

        void UpdateTalk()
        {
            if(talkingId<0)return;
            if(!talkingTo || !talkingTo.isActiveAndEnabled || PersonalScene || SceneTransition.transitionInProgress)
            {
                FinishTalk();
                return;
            }
            if(waitingToTalk!=null)
            {
                if(Now>=talkUntil){FinishTalk();plugin.Note("No reply from the farm. Try again.");}
                return;
            }
            var menu=talkingTo.selection;
            bool selecting=menu && menu.curChar==talkingTo &&
                (menu.gameObject.activeInHierarchy || menu.inventoryPage && menu.inventoryPage.characterSelection==menu &&
                    menu.inventoryPage.gameObject.activeInHierarchy);
            if(selecting || talkingTo.DialogueManager && talkingTo.DialogueManager.activeInHierarchy)
            {
                talkUntil=Now+.12f;
                return;
            }
            if(handheld() && opponent(handheld())==talkingTo || GameMenu && GameMenu.notification.activeInHierarchy)
            {
                talkUntil=Now+gameToWords;
                return;
            }
            if(Now<talkUntil || pending)return;
            // Commit gifts and proposals before someone else opens the same menu.
            foreach(int i in native.npc)if(((CharacterInfo)native.game.objects[i]).id==talkingId)Touch(i);
            Scan(false);
            FinishTalk();
        }
    }

    [HarmonyPatch]
    static class Conversation
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GenericCharacter),"OnPlayerInteract");
            yield return AccessTools.DeclaredMethod(typeof(Shopkeeper),"OnPlayerInteract");
            yield return AccessTools.DeclaredMethod(typeof(GenericCharacter),"OnPlayerTalkShortcut");
            yield return AccessTools.DeclaredMethod(typeof(GenericCharacter),"StartIntroDialogue");
            yield return AccessTools.DeclaredMethod(typeof(GenericCharacter),"StartCharGenericDialogue");
        }

        static bool Prefix(GenericCharacter __instance,MethodBase __originalMethod) =>
            Plugin.Current?.Talk(__instance,__originalMethod)!=false;
    }
}
