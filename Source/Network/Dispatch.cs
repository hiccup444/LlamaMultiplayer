using System;
using System.Collections.Generic;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        readonly Messages messages;
        readonly Queue<Parcel> waiting=new Queue<Parcel>();

        internal void Send(string peer,Parcel msg,bool reliable=true)
        {
            if(disconnected || peer==Me) return;
            Deliver(peer,Wire.Pack(msg),reliable);
        }

        // The host's own requests go through the same handlers as everyone else's.
        internal void AskHost(Parcel m,bool reliable=true)
        {
            if(Hosting){messages.requests[m.op](Me,m);return;}
            m.token=token;
            Send(link.Owner,m,reliable);
        }

        internal void Tell(string who,Parcel m)
        {
            if(who==Me)messages.updates[m.op](m);
            else Send(who,m);
        }

        internal void Broadcast(Parcel msg,string except=null,bool reliable=true,string onlyArea=null)
        {
            if(disconnected)return;
            byte[] bytes=null;
            foreach(var pair in people)
            {
                if(pair.Key==Me || pair.Key==except || (onlyArea!=null && pair.Value.area!=onlyArea)) continue;
                if(bytes==null) bytes=Wire.Pack(msg);
                Deliver(pair.Key,bytes,reliable);
            }
        }

        readonly Dictionary<string,string> greeted=new Dictionary<string,string>();
        readonly HashSet<string> lost=new HashSet<string>();

        // One person's broken connection shouldn't end the farm for everyone.
        internal void Deliver(string peer, byte[] bytes, bool reliable)
        {
            if(lost.Contains(peer))return;
            try {link.Send(peer,bytes,reliable);}
            catch(InvalidOperationException e)
            {
                plugin.Trace("Lost "+peer+": "+e.Message);
                lost.Add(peer);
            }
        }

        void DropLost()
        {
            if(lost.Count==0)return;
            var gone=new List<string>(lost);
            lost.Clear();
            if(!Hosting){plugin.Fail("Lost connection to the host.",true);return;}
            foreach(string who in gone)
            {
                link.Close(who);
                Gone(who);
            }
        }

        readonly Dictionary<string,float> told=new Dictionary<string,float>();

        // We gave up on them, but they don't know that. Anything they do now would be lost.
        void Forgotten(string who)
        {
            const float again=5; // seconds
            if(told.TryGetValue(who,out float last) && Now-last<again)return;
            told[who]=Now;
            Send(who,new Parcel{op="bye",name=disconnectNotice,pose=1});
        }

        const string disconnectNotice="You were disconnected. Rejoin the farm.";

        void Receive(string who,byte[] bytes)
        {
            if(disconnected)return;
            try
            {
                if(!Wire.IsMotion(bytes)){Handle(who,Wire.Unpack(bytes));return;}
                foreach(var step in MotionWire.Read(bytes))Handle(who,step);
            }
            catch(Exception e)
            {
                plugin.Warn("Couldn't apply a multiplayer update",e);
                if(Hosting) Drop(who,"The host couldn't apply your last change. Rejoin the farm.");
                else plugin.Fail("World update failed.",true);
            }
        }

        // An old connection's last packets can still arrive after someone rejoined.
        static bool Current(Member sender,Parcel m) => MotionWire.Handles(m.op)?m.person==sender.number:m.token==sender.token;

        void Handle(string who,Parcel m)
        {
            if(m==null || string.IsNullOrEmpty(m.op)) return;
            if(!Hosting)
            {
                if(who!=link.Owner) return;
                lastHost=Now;
                Client(m);
                return;
            }
            if(who==Me) return;
            if(farm!=null && farm.banned.Contains(who))
            {
                if(m.op=="hello")Send(who,new Parcel{op="bye",name=banNotice});
                return;
            }
            if(m.op=="hello")
            {
                if(m.version!=Wire.Version) Send(who,new Parcel{op="bye",name=Wire.Mismatch(Wire.Version)});
                else if(PackList.Difference(wardrobe,m.wardrobe) is string reason)
                    Send(who,new Parcel{op="bye",instance=m.instance,name=reason});
                else if(m.instance==null || !greeted.TryGetValue(who,out var known) || known!=m.instance)
                {
                    // Their game closed without saying goodbye. The old connection is no use to them.
                    if(people.ContainsKey(who))Gone(who);
                    greeted[who]=m.instance;
                    Admit(who,null,m);
                }
                return;
            }
            if(m.op=="profile" && m.data!=null) {Admit(who,m.data);return;}
            if(!people.TryGetValue(who,out var sender))
            {
                if((m.token!=null || m.person!=0) && m.op!="leave")Forgotten(who);
                return;
            }
            if(!Current(sender,m))return;
            sender.heard=Now;
            // Movement piles up while either game is loading. It's cheap to catch up on.
            if(!messages.unlimited.Contains(m.op))
            {
                if(Now-sender.window>1){sender.window=Now;sender.commands=0;}
                if(++sender.commands>120){Drop(who,"Too many updates at once. Rejoin the farm.");return;}
            }
            if(m.op=="ping")return;
            if(messages.requests.TryGetValue(m.op,out var handle)){handle(who,m);return;}
            if(m.seq!=sender.last+1 || m.seq<=0) return;
            FlushBefore(m);
            sender.last=m.seq;
            Commit(who,m);
        }

        void Client(Parcel m,bool queued=false)
        {
            if((m.op=="welcome" || m.op=="bye") && m.instance!=null && m.instance!=greeting)return;
            if(m.op=="bye"){ if(!exitConfirmed)plugin.Fail(m.name,m.pose==1);return; }
            if(m.op=="overnight" && !started){WaitingToJoin=true;return;}
            if(m.op=="create" || m.op=="welcome")WaitingToJoin=false;
            if(m.op=="create" && !started)
            {
                newFarmer=true;
                plugin.Create(()=>{
                    if(Plugin.Current!=this)return;
                    lastHost=Now;
                    Send(link.Owner,new Parcel{op="profile",data=Closet.Capture(native.Capture(Native.player))});
                });
                return;
            }
            if(m.op=="welcome" && !started)
            {
                string mismatch=PackList.Difference(m.wardrobe,wardrobe);
                if(mismatch!=null){plugin.Fail(mismatch);return;}
                WardrobeApi.FarmSettings(m.wardrobe);
                priorVisit?.Restore(m);
                priorVisit=null;
                started=true;
                token=m.token;
                farmName=m.name;
                homes=m.homes;
                visitingKids.Update(m.kids);
                adoptions=m.adoptions;
                missedMorning=m.pose==1;
                family=m.family;
                namingParent=m.namingParent;
                parents=m.parents;
                nurseryVersion=m.nurseryVersion;
                worldSeed=m.seed;
                soloRun=m.run;
                MazeSettings(m);
                people=m.people;
                UpdateLeaders();
                ground.visible=m.loot;
                foreach(var p in m.previous) versions[p.Key]=p.Value;
                foreach(int i in new[]{Native.items,Native.boxes})native.received[i]=m.rows[i];
                native.Begin(plugin.menu,m.rows);
                return;
            }
            if(!started) return;
            if(!messages.updates.TryGetValue(m.op,out var handle))
            {
                if(m.op!="ping")plugin.Trace("Nothing handles "+m.op);
                return;
            }
            // Nothing may overtake an older change. Someone leaving doesn't get another farmer, and still needs the last answer.
            bool last=queued && leavingFarm && (m.op=="answer" || m.op=="patch");
            if((!running || !hero && !last || !queued && waiting.Count>0) && messages.needFarm.Contains(m.op))
            {
                if(waiting.Count>=512)throw new InvalidOperationException("Too many updates while loading.");
                waiting.Enqueue(m);
                return;
            }
            handle(m);
        }
    }
}
