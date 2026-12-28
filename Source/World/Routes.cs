using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using HarmonyLib;

namespace LlamaCoop
{
    internal sealed class Delay
    {
        public int id,day,minutes,start;
        public float x,y;
        public string area,by;
        public bool walking,stopped;
        public Direction? facing;
        [Newtonsoft.Json.JsonIgnore] internal float expires;
    }

    internal sealed class Routes
    {
        Dictionary<int,Delay> changes=new Dictionary<int,Delay>();
        internal bool Changed(int id) => changes.ContainsKey(id);
        readonly HashSet<int> reconcile=new HashSet<int>();
        int lastMinute=-1;
        internal void Reconcile(CharacterManager manager,CurTime clock)
        {
            if(!manager || !manager.characterGroup)return;
            int minute=(int)clock.time/60;
            if(minute!=lastMinute)foreach(var p in changes) if(p.Value.by==null)reconcile.Add(p.Key);
            lastMinute=minute;
            if(reconcile.Count==0)return;
            foreach(var info in manager.characterGroup.characters)
                if(info && reconcile.Contains(info.id))manager.ReconcileActor(info);
            reconcile.Clear();
        }
        internal string Snapshot() => Wire.Json(changes);
        internal void Restore(string data,string clock)
        {
            Read(data);
            var saved=Newtonsoft.Json.Linq.JObject.Parse(clock);
            int minute=(int)((float)saved["time"]/60);
            foreach(var d in changes.Values)
            {
                if(d.by!=null)d.minutes+=Math.Max(0,minute-d.start);
                d.by=null;
                d.walking=d.stopped=false;
                d.facing=null;
            }
        }
        internal void Read(string data)
        {
            var next=Wire.Read<Dictionary<int,Delay>>(data);
            foreach(var row in changes)
                if(!next.ContainsKey(row.Key))reconcile.Add(row.Key);
            foreach(var row in next)
                if(!changes.TryGetValue(row.Key,out var old) || old.by!=row.Value.by ||
                    old.day!=row.Value.day || old.minutes!=row.Value.minutes || old.area!=row.Value.area)
                    reconcile.Add(row.Key);
            changes=next;
        }
        internal bool Stop(int id,out Delay value) => changes.TryGetValue(id,out value) && value.by!=null;
        internal bool Talking(string who)
        {
            foreach(var delay in changes.Values)
                if(!delay.walking && delay.by==who)return true;
            return false;
        }
        internal int Offset(int id,CurTime clock)
        {
            if(!changes.TryGetValue(id,out var d) || d.day!=clock.days)return 0;
            return d.minutes+(d.by==null?0:Math.Max(0,(int)(clock.time/60)-d.start));
        }
        internal bool Talk(string who,string area,int id,float x,float y,CurTime clock)
        {
            if(Stop(id,out var hold) && (!hold.walking || hold.area!=area))return false;
            reconcile.Add(id);
            changes[id]=new Delay{id=id,by=who,area=area,x=x,y=y,day=clock.days,
                minutes=Offset(id,clock),start=(int)(clock.time/60)};
            return true;
        }

        // Keep the actor on this side until the area owner sees them leave.
        internal bool Waiting(string who,string area,List<WaitPoint> waiting,CurTime clock)
        {
            bool dirty=false;
            foreach(var d in changes.Values)
                if(d.by==who && d.walking && !waiting.Any(p=>p.id==d.id))
                {
                    Resume(d,clock);
                    dirty=true;
                }
            foreach(var p in waiting)
            {
                if(Stop(p.id,out var current))
                {
                    if(current.by==who && current.walking)
                    {
                        current.expires=Time.realtimeSinceStartup+5;
                        if(current.stopped!=p.stopped || current.facing!=p.facing || p.stopped &&
                            (Math.Abs(current.x-p.x)>.05f || Math.Abs(current.y-p.y)>.05f))dirty=true;
                        current.stopped=p.stopped;
                        current.facing=p.facing;
                        current.x=p.x;
                        current.y=p.y;
                    }
                    continue;
                }
                changes[p.id]=new Delay{id=p.id,by=who,area=area,x=p.x,y=p.y,walking=true,stopped=p.stopped,facing=p.facing,
                    day=clock.days,minutes=Offset(p.id,clock),start=(int)(clock.time/60),expires=Time.realtimeSinceStartup+5};
                dirty=true;
            }
            return dirty;
        }
        void Resume(Delay d,CurTime clock)
        {
            d.minutes=Offset(d.id,clock);
            d.by=null;
            d.walking=d.stopped=false;
            d.facing=null;
            reconcile.Add(d.id);
        }
        internal bool Release(string who,CurTime clock,bool all=true)
        {
            bool dirty=false;
            foreach(var d in changes.Values)
                if(d.by==who && (all || !d.walking)){Resume(d,clock);dirty=true;}
            return dirty;
        }
        internal void Renew()
        {
            foreach(var d in changes.Values)
                if(d.walking)d.expires=Time.realtimeSinceStartup+5;
        }
        internal bool Tick(CurTime clock)
        {
            bool dirty=false;
            foreach(var d in changes.Values)
            {
                if(d.day!=clock.days)
                {
                    // A late chat can outlast the day. Yesterday's delay shouldn't.
                    if(!d.walking && d.by!=null)
                    {
                        d.day=clock.days;
                        d.start=(int)(clock.time/60);
                        d.minutes=0;
                    }
                    reconcile.Add(d.id);
                    dirty=true;
                }
                else if(d.walking && Time.realtimeSinceStartup>d.expires)
                {
                    Resume(d,clock);
                    dirty=true;
                }
            }
            if(dirty) foreach(int id in reconcile) if(changes.TryGetValue(id,out var old) && old.day!=clock.days) changes.Remove(id);
            return dirty;
        }
        internal void Enforce(string area,LocalArea local,bool owner)
        {
            foreach(var entry in local.characters)
            {
                var c=entry.Value;
                if(!c)continue;
                bool held=Stop(entry.Key,out var hold);
                bool pin=held && hold.area==area && (!hold.walking || hold.stopped && !owner);
                local.SetHold(c,pin ? hold : null);
                if(!held)
                {
                    if(local.hidden.Contains(c) && local.manager)
                    {
                        var route=local.manager.Resolve(c.info,false);
                        if(route.scheduleScene!=area)continue;
                        local.hidden.Remove(c);
                        c.gameObject.SetActive(true);
                        local.manager.ReconcileActor(c.info);
                    }
                    continue;
                }
                if(hold.area!=area)
                {
                    if(c.gameObject.activeSelf) {local.hidden.Add(c);c.gameObject.SetActive(false);}
                }
            }
        }
    }

    [HarmonyPatch(typeof(CharacterManager),"CheckCharacterMovement")]
    static class Departures
    {
        static void Prefix(CharacterManager __instance,string time,out List<int> __state)
        {
            __state=null;
            var s=Plugin.Current;
            if(s==null || !s.running || !__instance.movementDict.TryGetValue(time,out var row) ||
                !row.charIds.Any(s.Routes.Changed))return;
            __state=row.charIds;
            row.charIds=__state.Where(id=>!s.Routes.Changed(id)).ToList();
        }
        static void Finalizer(CharacterManager __instance,string time,List<int> __state)
        {
            if(__state!=null && __instance.movementDict.TryGetValue(time,out var row)) row.charIds=__state;
        }
    }

    // Only shift the clock for this route.
    [HarmonyPatch(typeof(CharacterManager),"Project")]
    static class Schedule
    {
        [ThreadStatic] internal static int delay;
        internal static (int id,Vector2 at)? leaving; // still on their way out of this area
        static void Prefix(CharacterInfo info,out int __state)
        {
            __state=delay;
            var s=Plugin.Current;
            delay=s!=null && s.running && info ? s.Routes.Offset(info.id,s.native.Clock):0;
        }
        static void Postfix(CharacterInfo info,ref CharacterManager.Whereabouts __result)
        {
            var s=Plugin.Current;
            if(s!=null && info && leaving?.id==info.id)
            {
                __result.scheduleScene=__result.canonicalScene=s.area;
                __result.scheduleLocation=__result.canonicalLocation=leaving.Value.at;
                __result.handoff=false;
                return;
            }
            if(s==null || !s.running || !info || !s.Routes.Stop(info.id,out var d) || d.walking && d.area==s.area && (!d.stopped || s.simulation==s.Me))return;
            __result.scheduleScene=__result.canonicalScene=d.area;
            __result.scheduleLocation=__result.canonicalLocation=new Vector2(d.x,d.y);
            __result.handoff=false;
        }
        static void Finalizer(int __state) {delay=__state;}
    }

    [HarmonyPatch(typeof(CharacterManager),"NowMinutes")]
    static class RouteClock
    {
        static void Postfix(CurTime t,ref int __result)
        {
            if(Schedule.delay>0)__result=Math.Max(0,((int)(t.time/60)-Schedule.delay)/10*10);
        }
    }
}
