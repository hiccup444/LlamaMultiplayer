namespace LlamaCoop
{
    internal sealed class Meetup
    {
        readonly Session session;
        internal Meetup(Session session) {this.session=session;}

        internal string caller;
        internal float calledUntil;
        float nextCall;

        internal void Call(string id)
        {
            var plugin=session.plugin;
            if(id==session.Me)return;
            if(!session.people.TryGetValue(id,out var friend)){plugin.Note("That farmer left.");return;}
            if(friend.watching || friend.area==null){plugin.Note(friend.name+" is busy.");return;}
            if(session.Now<nextCall){plugin.Note("Give them a moment to respond.");return;}
            nextCall=session.Now+10;
            session.AskHost(new Parcel{op="call",key=id});
            plugin.Note("Called "+friend.name+".");
        }

        [FromGuest("call")]
        void RelayCall(string from,Parcel m)
        {
            if(from==m.key || m.key==null || !session.people.TryGetValue(m.key,out var target) || target.watching)return;
            session.Tell(m.key,new Parcel{op="call",key=from});
        }

        [FromHost("call")]
        void ReceiveCall(Parcel m)
        {
            if(session.Watching || !session.people.TryGetValue(m.key,out var farmer))return;
            caller=m.key;
            calledUntil=session.Now+45;
            session.rosterVersion++;
            session.plugin.Note(farmer.name+" wants to meet up. Open Multiplayer to find them.");
        }
    }
}
