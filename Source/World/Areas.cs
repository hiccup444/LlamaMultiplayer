using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class Member
    {
        public string chest;
        public HashSet<int> leading;
        public string name, area, look;
        public float x, y;
        public int direction,pose;
        public int? mount;
        public bool wet;
        public bool ready, moving, female, watching, promised;
        [JsonIgnore] internal View screen;
        [JsonIgnore] internal int[] nearby;
        [JsonIgnore] public float heard, window, saveAt;
        [JsonIgnore] internal long saveRequest,receipt;
        [JsonIgnore] public int commands;
        [JsonIgnore] public long last;
        [JsonIgnore] internal int speaking=-1;
        [JsonIgnore] internal bool talking,returning;
        [JsonIgnore] internal Vector2? spot;
        internal Vector2 MapPosition=>spot??new Vector2(x,y);
        internal bool OnGreen=>area=="MainScene" && Street.Contains(MapPosition);
        [JsonIgnore] internal long chat,jobTicket;
        [JsonIgnore] internal string job;
        [JsonIgnore] internal float jobUntil;
        internal bool Near(float px,float py,float range) =>
            (x-px)*(x-px)+(y-py)*(y-py)<=range*range;

        public long step,entered;
        public int number,visit; // a movement packet from before the last door doesn't belong here
        internal bool Positioned => step>entered;

        internal void Arrive(string next,long lastStep,int door)
        {
            area=next;
            spot=null;
            visit=door;
            entered=step=System.Math.Max(lastStep,step);
            screen=default;
            nearby=null;
            moving=false;
            mount=null;
            wet=false;
            x=y=0;
            direction=pose=0;
        }

        // A roster can arrive after a newer movement packet.
        internal void KeepPosition(Member old)
        {
            if(number!=old.number || area!=old.area || watching!=old.watching || visit!=old.visit || entered!=old.entered || step>=old.step)return;
            step=old.step;
            x=old.x;y=old.y;
            moving=old.moving;
            mount=old.mount;
            wet=old.wet;
            direction=old.direction;
            pose=old.pose;
            screen=old.screen;
            nearby=old.nearby;
        }
        [JsonIgnore] public string token;
    }

    internal sealed class Areas
    {
        const float maxCoordinate = 50_000;

        // A path with no destination can point to infinity.
        internal static bool ValidPoint(float x, float y) =>
            Mathf.Abs(x) < maxCoordinate && Mathf.Abs(y) < maxCoordinate;

        sealed class Room
        {
            internal string owner;
            internal long epoch;
            internal readonly List<string> present=new List<string>();
        }

        long next; // never starts over, so packets from an earlier owner stay old
        readonly Dictionary<string,Room> rooms=new Dictionary<string,Room>();
        internal void Enter(string area,string who)
        {
            if (!rooms.TryGetValue(area,out var room)) rooms[area]=room=new Room();
            if (!room.present.Contains(who)) room.present.Add(who);
            if (room.owner==null) {room.owner=who;room.epoch=++next;}
        }
        internal void Leave(string area,string who)
        {
            if (area==null || !rooms.TryGetValue(area,out var room)) return;
            room.present.Remove(who);
            if (room.owner!=who) return;
            room.epoch=++next;
            if (room.present.Count>0) room.owner=room.present[0];
            else rooms.Remove(area);
        }
        internal bool Pass(string area,string who)
        {
            if(area==null || !rooms.TryGetValue(area,out var room) || room.owner!=who || room.present.Count<2)return false;
            Leave(area,who);
            room.present.Add(who);
            return true;
        }
        internal int Count => rooms.Count;
        // Someone in a cutscene still hears that nobody runs their area anymore.
        internal Parcel Handoff(string area)
        {
            rooms.TryGetValue(area,out var room);
            return new Parcel{op="area",area=area,epoch=room?.epoch??next,key=room?.owner};
        }
        internal bool Owns(string area,string who,long epoch) => area!=null && rooms.TryGetValue(area,out var room) && room.owner==who && room.epoch==epoch;
        internal bool Owns(string area,string who) => area!=null && rooms.TryGetValue(area,out var room) && room.owner==who;
    }
}
