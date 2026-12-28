namespace LlamaCoop
{
    internal sealed class Chat
    {
        internal const int longest=160; // characters
        readonly Session session;
        internal Chat(Session session){this.session=session;}

        internal void Say(string text)
        {
            text=text?.Trim();
            if(!string.IsNullOrEmpty(text))session.AskHost(new Parcel{op="say",data=text});
        }

        [FromGuest("say")]
        void Relay(string from,Parcel m)
        {
            if(string.IsNullOrWhiteSpace(m.data) || m.data.Length>longest || !session.people.TryGetValue(from,out var farmer))return;
            var line=new Parcel{op="said",name=farmer.name,data=m.data.Replace('\n',' ')};
            session.Broadcast(line);
            Said(line);
        }

        [FromHost("said")]
        void Said(Parcel m) => session.plugin.ui.AddLine(m.name+": "+m.data,true);
    }
}
