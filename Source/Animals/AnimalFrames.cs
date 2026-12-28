using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        readonly Dictionary<string,AnimalMotion> viewers=new Dictionary<string,AnimalMotion>();

        void SendAnimals()
        {
            // Count frames, not recipients. A late packet can still have the newest position for a pet.
            frame++;
            List<AnimalMotion.Sample> actors=null;
            foreach(var pair in people)
            {
                var other=pair.Value;
                if(pair.Key==Me || !other.Positioned || other.watching || other.area!=area)continue;
                if(!viewers.TryGetValue(pair.Key,out var feed))viewers[pair.Key]=feed=new AnimalMotion();
                if(actors==null)actors=local.Positions();
                var view=other.screen;
                if(view.w<=0)view=new View{x=other.x,y=other.y,w=14,h=8};
                var bytes=feed.Frame(actors,view,Now,other.nearby);
                other.nearby=null;
                if(bytes==null)continue;
                var packet=new Parcel{op="actors",seq=frame,epoch=epoch,viewer=other.number,
                    tracks=bytes,time=Now,x=view.x,y=view.y};
                if(Hosting)Send(pair.Key,packet,false);
                else
                {
                    packet.person=people[Me].number;
                    AskHost(packet,false);
                }
            }
        }

        static bool ValidFrame(Parcel m) => m.time >= 0 && m.time < float.MaxValue && Areas.ValidPoint(m.x, m.y) &&
            m.tracks != null && m.tracks.Length > 0 && m.tracks.Length <= AnimalMotion.stride * AnimalMotion.limit &&
            m.tracks.Length % AnimalMotion.stride == 0;

        [FromGuest("actors",limited:false)]
        void Actors(string who,Parcel m)
        {
            var sender=people[who];
            string to=Numbered(m.viewer);
            if(to==null || to==who || sender.watching || !ValidFrame(m) || people[to].watching || people[to].area!=sender.area ||
                !rooms.Owns(sender.area,who,m.epoch))return;
            m.person=0;
            if(to==Me)ReceiveAnimals(m);
            else Send(to,m,false);
        }

        [FromHost("actors")]
        void ReceiveAnimals(Parcel m)
        {
            if(Watching || m.epoch!=epoch || simulation==Me ||
                m.seq<=0 || m.seq<lastFrame-6 || !ValidFrame(m))return;
            // Consecutive packets can cover different animals.
            if(m.seq>lastFrame)lastFrame=m.seq;
            local.Read(m,Now);
        }
    }
}
