using System;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // Everyone has their own mailbox. Only the letters that changed are saved and sent, since the text comes with the game.
    internal sealed class Letters
    {
        const int welcomeDay=1; // the first letters explain the game, so late arrivals get those too
        readonly string blank;
        readonly Dictionary<int,Mail> original=new Dictionary<int,Mail>();

        internal Letters(Mailbox box)
        {
            blank=JsonUtility.ToJson(box);
            foreach(var mail in JsonUtility.FromJson<Letterbox>(blank).mailbox)
                if(!original.ContainsKey(mail.id))original.Add(mail.id,mail);
        }

        [Serializable]
        sealed class Letterbox {public Mail[] mailbox=null;}

        static bool Packed(string json) => json.StartsWith("{\"letters\"",StringComparison.Ordinal);

        internal string Pack(string json) => Packed(json)?json:Pack(JsonUtility.FromJson<Letterbox>(json).mailbox);

        internal string Pack(Mail[] mailbox)
        {
            var changed=new JObject();
            foreach(var mail in mailbox)
            {
                if(mail==null || !original.TryGetValue(mail.id,out var first) || changed[mail.id.ToString()]!=null ||
                    mail.day==first.day && mail.read==first.read && mail.deleted==first.deleted && mail.nextRepeatDay==first.nextRepeatDay)continue;
                changed[mail.id.ToString()]=new JArray(mail.day,mail.read?1:0,mail.nextRepeatDay,mail.deleted?1:0);
            }
            return Native.Compact(new JObject{["letters"]=changed});
        }

        internal string Unpack(string json)
        {
            if(!Packed(json))return json;
            var box=JObject.Parse(blank);
            var changed=(JObject)JObject.Parse(json)["letters"];
            foreach(var mail in box["mailbox"])
            {
                if(!(changed[(string)mail["id"]] is JArray state))continue;
                mail["day"]=state[0];
                mail["read"]=(int)state[1]!=0;
                mail["nextRepeatDay"]=state[2];
                mail["deleted"]=(int)state[3]!=0;
            }
            return Native.Compact(box);
        }

        // Keep the live letters. One of them may be open.
        internal void Apply(Mailbox box,string json,int today)
        {
            var changed=(JObject)JObject.Parse(Pack(json))["letters"];
            foreach(var mail in box.mailbox)
            {
                if(mail==null || !original.TryGetValue(mail.id,out var first))continue;
                var state=changed[mail.id.ToString()] as JArray;
                mail.day=state==null?first.day:(int)state[0];
                mail.read=state==null?first.read:(int)state[1]!=0;
                mail.nextRepeatDay=state==null?first.nextRepeatDay:(int)state[2];
                mail.deleted=state==null?first.deleted:(int)state[3]!=0;
            }
            box.UpdateUnread(today);
        }

        // Keep the letters someone read while the host was answering.
        internal static string Changes(int row,string before,string after)
        {
            var letters=Plugin.Current.native.letters;
            var old=(JObject)JObject.Parse(letters.Pack(before))["letters"];
            var edits=new JObject();
            foreach(var letter in ((JObject)JObject.Parse(letters.Pack(after))["letters"]).Properties())
                if(!JToken.DeepEquals(old[letter.Name],letter.Value))edits[letter.Name]=letter.Value;
            return edits.Count==0?null:Native.Compact(edits);
        }
        internal static string Merge(int row,string snapshot,string changes)
        {
            var packed=JObject.Parse(Plugin.Current.native.letters.Pack(snapshot));
            foreach(var letter in JObject.Parse(changes).Properties())packed["letters"][letter.Name]=letter.Value;
            return Native.Compact(packed);
        }

        // The gift from a letter was undone, so leave that letter unopened.
        internal string Unclaimed(string before,string after)
        {
            var old=(JObject)JObject.Parse(Pack(before))["letters"];
            var packed=JObject.Parse(Pack(after));
            foreach(var letter in new List<JProperty>(((JObject)packed["letters"]).Properties()))
            {
                if(!original.TryGetValue(int.Parse(letter.Name),out var first) || string.IsNullOrWhiteSpace(first.itemId) || (int)letter.Value[1]==0)continue;
                var state=old[letter.Name];
                if(state==null?first.read:(int)state[1]!=0)continue;
                if(state==null)letter.Remove();else letter.Value=state.DeepClone();
            }
            return Native.Compact(packed);
        }

        // About the farm rather than one person: adoptions, buildings, the museum, harvests and repairs.
        internal static readonly HashSet<int> farmNews=new HashSet<int>
            {388,389,390,391,393,394,395,396,397,398,399,400,401,402,403,405,408,409,410,426};
        internal const int unsorted=Mailbox.LockedDay+2; // SortOldNews checks these once the farm has loaded

        // Letters sent before someone moved in were never theirs.
        internal string Arriving(int today)
        {
            var changed=new JObject();
            foreach(var mail in original.Values)
            {
                if(farmNews.Contains(mail.id))changed[mail.id.ToString()]=new JArray(unsorted,0,-1,0);
                if(mail.day>today)continue;
                bool welcome=mail.day<=welcomeDay;
                changed[mail.id.ToString()]=new JArray(welcome?today:mail.day,0,-1,welcome?0:1);
            }
            return Native.Compact(new JObject{["letters"]=changed});
        }
    }

    internal sealed partial class Session
    {
        static readonly System.Reflection.MethodInfo eventLetters=AccessTools.PropertyGetter(typeof(EventController),"EventMail");
        bool mailDue,morningNews,sortedNews;

        // Someone new shouldn't hear about a barn that was built last year.
        void SortOldNews(EventController events)
        {
            sortedNews=true;
            var waiting=new Dictionary<int,Mail>();
            foreach(var mail in events.mailbox.mailbox)
                if(mail!=null && mail.day==Letters.unsorted)waiting[mail.id]=mail;
            if(waiting.Count==0)return;
            foreach(var (id,happened) in ((int,Func<bool>)[])eventLetters.Invoke(events,null))
            {
                if(!waiting.TryGetValue(id,out var mail))continue;
                mail.deleted=happened();
                mail.day=mail.deleted?native.Clock.days:Mailbox.LockedDay;
            }
            mailDue=true; // today's invitation is for them too
            Touch(Native.mailbox);
        }

        // The host's own overnight event does this for them.
        void CheckMail()
        {
            if(!mailDue && sortedNews || ChangingDay || !clock || !clock.EventController || SceneTransition.transitionInProgress ||
                !clock.EventController.TryGetComponent<EventController>(out var events) || !events.mailbox)return;
            if(!sortedNews)SortOldNews(events);
            if(!mailDue)return;
            mailDue=false;
            const int mostLetters=3;
            int sent=0,limit=UnityEngine.Random.Range(1,mostLetters+1);
            while(sent<limit && events.mailbox.UnlockOneHeartMail(events.characterGroup,native.Clock.days))sent++;
            if(events.ReleaseOneEventLetter())sent++;
            if(sent!=0)Touch(Native.mailbox);
            ShowMailFlag();
        }

        internal static void ShowMailFlag()
        {
            var box=UnityEngine.Object.FindFirstObjectByType<MailBoxController>();
            if(box)box.checkAlert();
        }
    }
}
