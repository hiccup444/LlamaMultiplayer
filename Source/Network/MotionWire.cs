using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LlamaCoop
{
    // Movement goes out many times a second, so it leaves out whatever the other side already knows.
    static class MotionWire
    {
        internal const byte farmers=1,herd=2,relayedHerd=3,town=4; // 0 is zipped JSON
        internal const int mostNearby=16;
        const int largest=4096,mostPeople=128;
        const float stepUnits=256,cameraUnits=32,sizeUnits=256,spotUnits=50,targetUnits=256; // Spot rounds to 50ths too
        // What a step includes
        const byte walking=1,wet=2,riding=4,camera=8,asking=16,leading=32,shortPosition=64,shortSequence=128;
        // A nearby animal fits its offset and pose in four bytes. The top bit marks one that doesn't.
        const uint far=1u<<31;
        const int xBits=11,yBits=12;

        internal static bool Handles(string op) => op=="motion" || op=="actors" || op=="town";

        internal static byte[] Pack(Parcel m) => m.op=="motion"?Packets(new List<Parcel>{m},true).Single():m.op=="town"?PackTown(m):PackHerd(m);

        // Everyone who took a step since the last packet. Only whoever runs the area needs to know what they can see.
        // After a hitch there can be more steps than one packet holds.
        internal static IEnumerable<byte[]> Packets(List<Parcel> steps,bool views)
        {
            using(var buffer=new MemoryStream(32*steps.Count))
            using(var w=new BinaryWriter(buffer))
            {
                w.Write(farmers);
                foreach(var step in steps)
                {
                    int before=(int)buffer.Length;
                    Write(w,step,views);
                    if(buffer.Length<=largest)continue;
                    var all=buffer.ToArray();
                    var full=new byte[before];
                    System.Array.Copy(all,full,before);
                    yield return full;
                    buffer.SetLength(1);
                    buffer.Position=1;
                    w.Write(all,before,all.Length-before);
                }
                yield return buffer.ToArray();
            }
        }

        static bool FitsStep(float value) => value>=short.MinValue/stepUnits && value<=short.MaxValue/stepUnits;

        static void Write(BinaryWriter w,Parcel m,bool views)
        {
            bool sees=views && m.width>0,asks=views && m.nearby!=null,leads=m.tracks!=null;
            float x=m.x,y=m.y;
            bool close=FitsStep(x) && FitsStep(y),small=(ulong)m.seq<=ushort.MaxValue;
            w.Write((byte)((m.walking?walking:0)|(m.wet?wet:0)|(m.mount.HasValue?riding:0)|(sees?camera:0)|
                (asks?asking:0)|(leads?leading:0)|(close?shortPosition:0)|(small?shortSequence:0)));
            w.Write((ushort)m.person);
            w.Write((byte)m.visit);
            if(small)w.Write((ushort)m.seq);
            else w.Write((uint)m.seq);
            if(close)
            {
                short px=Short(x*stepUnits),py=Short(y*stepUnits);
                w.Write(px);
                w.Write(py);
                // Measure the camera from the spot they'll read.
                x=px/stepUnits;
                y=py/stepUnits;
            }
            else{w.Write(x);w.Write(y);}
            w.Write((byte)(m.count|m.pose<<4));
            if(m.mount.HasValue)WriteNumber(w,m.mount.Value);
            if(sees)
            {
                w.Write(Short((m.cx-x)*cameraUnits));
                w.Write(Short((m.cy-y)*cameraUnits));
                w.Write(Size(m.width));
                w.Write(Size(m.height));
            }
            if(asks)
            {
                if(m.nearby.Length>mostNearby)throw new InvalidDataException();
                w.Write((byte)m.nearby.Length);
                int last=0;
                foreach(int id in m.nearby){WriteNumber(w,id-last);last=id;}
            }
            if(!leads)return;
            w.Write(m.time);
            WriteAnimals(w,m.tracks);
        }

        static Parcel ReadStep(BinaryReader r)
        {
            int has=r.ReadByte();
            bool close=(has&shortPosition)!=0,small=(has&shortSequence)!=0;
            var m=new Parcel{op="motion",walking=(has&walking)!=0,wet=(has&wet)!=0,
                person=r.ReadUInt16(),visit=r.ReadByte(),seq=small?r.ReadUInt16():r.ReadUInt32(),
                x=close?r.ReadInt16()/stepUnits:r.ReadSingle(),y=close?r.ReadInt16()/stepUnits:r.ReadSingle()};
            int look=r.ReadByte();
            m.count=look&15;
            m.pose=look>>4;
            if((has&riding)!=0)m.mount=ReadNumber(r);
            if((has&camera)!=0)
            {
                m.cx=m.x+r.ReadInt16()/cameraUnits;
                m.cy=m.y+r.ReadInt16()/cameraUnits;
                m.width=r.ReadUInt16()/sizeUnits;
                m.height=r.ReadUInt16()/sizeUnits;
            }
            if((has&asking)!=0)
            {
                int count=r.ReadByte();
                if(count>mostNearby)throw new InvalidDataException();
                m.nearby=new int[count];
                for(int i=0,last=0;i<count;i++)m.nearby[i]=last+=ReadNumber(r);
            }
            if((has&leading)!=0)
            {
                m.time=r.ReadSingle();
                m.tracks=ReadAnimals(r);
            }
            return m;
        }

        // The epoch belongs to one area and one person running it, so the area's name isn't needed.
        static byte[] PackHerd(Parcel m)
        {
            using(var buffer=new MemoryStream(32+(m.tracks?.Length??0)))
            using(var w=new BinaryWriter(buffer))
            {
                bool relayed=m.person!=0;
                w.Write(relayed?relayedHerd:herd);
                if(relayed)
                {
                    w.Write((ushort)m.person);
                    w.Write((ushort)m.viewer);
                }
                w.Write((uint)m.epoch);
                w.Write((uint)m.seq);
                w.Write(m.x);
                w.Write(m.y);
                w.Write(m.time);
                WriteAnimals(w,m.tracks);
                return buffer.ToArray();
            }
        }

        static byte[] PackTown(Parcel m)
        {
            using(var buffer=new MemoryStream(16+12*m.spots.Count))
            using(var w=new BinaryWriter(buffer))
            {
                w.Write(town);
                w.Write((ushort)m.person);
                w.Write((uint)m.epoch);
                w.Write((uint)m.seq);
                w.Write((byte)m.spots.Count);
                foreach(var spot in m.spots)
                {
                    WriteNumber(w,spot.id<<1|(spot.moving?1:0));
                    if(spot.id>=Classmate.first)w.Write((byte)(spot.leg|(spot.roaming?128:0)));
                    WriteNumber(w,UnityEngine.Mathf.RoundToInt(spot.x*spotUnits));
                    WriteNumber(w,UnityEngine.Mathf.RoundToInt(spot.y*spotUnits));
                    if(!spot.moving)continue;
                    WriteNumber(w,UnityEngine.Mathf.RoundToInt(spot.toX*targetUnits));
                    WriteNumber(w,UnityEngine.Mathf.RoundToInt(spot.toY*targetUnits));
                }
                return buffer.ToArray();
            }
        }

        static Parcel ReadTown(BinaryReader r)
        {
            var m=new Parcel{op="town",person=r.ReadUInt16(),epoch=r.ReadUInt32(),seq=r.ReadUInt32(),spots=new List<TownSpot>()};
            int count=r.ReadByte();
            if(count>mostPeople)throw new InvalidDataException();
            for(int i=0;i<count;i++)
            {
                int id=ReadNumber(r);
                var spot=new TownSpot{id=id>>1,moving=(id&1)!=0};
                if(spot.id>=Classmate.first)
                {
                    byte leg=r.ReadByte();
                    spot.leg=(byte)(leg&127);
                    spot.roaming=(leg&128)!=0;
                }
                spot.x=ReadNumber(r)/spotUnits;
                spot.y=ReadNumber(r)/spotUnits;
                if(spot.moving){spot.toX=ReadNumber(r)/targetUnits;spot.toY=ReadNumber(r)/targetUnits;}
                m.spots.Add(spot);
            }
            return m;
        }

        internal static List<Parcel> Read(byte[] data)
        {
            if(data.Length>largest)throw new InvalidDataException();
            var read=new List<Parcel>();
            using(var buffer=new MemoryStream(data,false))
            using(var r=new BinaryReader(buffer))
            {
                byte kind=r.ReadByte();
                if(kind==farmers)
                {
                    while(buffer.Position<buffer.Length)read.Add(ReadStep(r));
                    return read;
                }
                if(kind==town)
                {
                    read.Add(ReadTown(r));
                    if(buffer.Position!=buffer.Length)throw new InvalidDataException();
                    return read;
                }
                var m=new Parcel{op="actors"};
                if(kind==relayedHerd)
                {
                    m.person=r.ReadUInt16();
                    m.viewer=r.ReadUInt16();
                }
                m.epoch=r.ReadUInt32();
                m.seq=r.ReadUInt32();
                m.x=r.ReadSingle();
                m.y=r.ReadSingle();
                m.time=r.ReadSingle();
                m.tracks=ReadAnimals(r);
                if(buffer.Position!=buffer.Length)throw new InvalidDataException();
                read.Add(m);
                return read;
            }
        }

        static void WriteAnimals(BinaryWriter w,byte[] tracks)
        {
            int count=(tracks?.Length??0)/AnimalMotion.stride,last=0;
            w.Write((byte)count);
            for(int i=0;i<count*AnimalMotion.stride;i+=AnimalMotion.stride)
            {
                int id=System.BitConverter.ToInt32(tracks,i);
                short x=System.BitConverter.ToInt16(tracks,i+4),y=System.BitConverter.ToInt16(tracks,i+6);
                byte pose=tracks[i+8];
                // They're listed in the same order every time, so most are one more than the last.
                WriteNumber(w,id-last);
                last=id;
                if(Fits(x,xBits) && Fits(y,yBits))
                {
                    w.Write(pose|(uint)(x&(1<<xBits)-1)<<8|(uint)(y&(1<<yBits)-1)<<8+xBits);
                    continue;
                }
                w.Write(far|pose);
                w.Write(x);
                w.Write(y);
            }
        }

        static byte[] ReadAnimals(BinaryReader r)
        {
            int count=r.ReadByte(),last=0;
            if(count>AnimalMotion.limit)throw new InvalidDataException();
            var tracks=new byte[count*AnimalMotion.stride];
            for(int i=0;i<tracks.Length;i+=AnimalMotion.stride)
            {
                last+=ReadNumber(r);
                uint bits=r.ReadUInt32();
                bool near=(bits&far)==0;
                int x=near?Signed(bits>>8,xBits):r.ReadInt16();
                int y=near?Signed(bits>>8+xBits,yBits):r.ReadInt16();
                AnimalMotion.Put(tracks,i,last);
                AnimalMotion.Put(tracks,i+2,last>>16);
                AnimalMotion.Put(tracks,i+4,x);
                AnimalMotion.Put(tracks,i+6,y);
                tracks[i+8]=(byte)bits;
            }
            return tracks;
        }

        static bool Fits(int value,int bits) => value>=-(1<<bits-1) && value<1<<bits-1;
        static int Signed(uint value,int bits) => (int)(value<<32-bits)>>32-bits;
        static short Short(float value) => (short)UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(value),short.MinValue,short.MaxValue);
        static ushort Size(float value) => (ushort)UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(value*sizeUnits),1,ushort.MaxValue);

        // Seven bits at a time, with the sign in the lowest one. Small steps in either direction take one byte.
        static void WriteNumber(BinaryWriter w,int number)
        {
            uint left=(uint)(number<<1^number>>31);
            for(;left>127;left>>=7)w.Write((byte)(left|128));
            w.Write((byte)left);
        }

        static int ReadNumber(BinaryReader r)
        {
            uint all=0;
            for(int shift=0;shift<35;shift+=7)
            {
                byte next=r.ReadByte();
                all|=(uint)(next&127)<<shift;
                if(next<128)return (int)(all>>1)^-(int)(all&1);
            }
            throw new InvalidDataException();
        }
    }
}
