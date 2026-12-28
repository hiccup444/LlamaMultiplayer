using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace LlamaCoop
{
    internal sealed class Parcel
    {
        public FamilyDays? family;
        public string namingParent;
        public Dictionary<int,Parent> parents;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public int nurseryVersion;
        public Youngster[] kids;
        public string op, key, area, name, data, item, instance, version, token;
        public PackList wardrobe;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public long seq, epoch;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public int count,pose;
        public int? mount;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public bool wet,mailbox;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public int seed,run;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public float cx,cy;
        internal float width,height; // only in movement, like the next three lines
        internal int person,visit,viewer;
        internal bool walking;
        internal List<TownSpot> spots;
        public byte[] tracks,kept;
        public HerdUpdate herd;
        public List<string> finds;
        public int[] nearby;
        public string animalEdits, strayEdits;
        public string rainTint;
        public AdoptionProgress adoptions;
        [JsonProperty(DefaultValueHandling=DefaultValueHandling.Ignore)] public float x, y, time;
        public Dictionary<int,string> rows;
        public Dictionary<int,long> previous;
        public Dictionary<string,Member> people;
        public List<Couple> couples;
        public Address[] homes;
        public Dictionary<string,Loot> loot;
    }

    internal static class Wire
    {
        // The last part changes when two builds of the same version can't talk to each other.
        internal static string Mismatch(string host) => "You need the same game and mod versions. Host: "+host+". You: "+Version+".";
        internal static string Version => UnityEngine.Application.version+"/"+Plugin.Version+"/38";
        internal const int maxPacketBytes = 500_000;
        internal const int maxUncompressedBytes = 4 * 1024 * 1024;
        static readonly JsonSerializerSettings options = new JsonSerializerSettings {
            MaxDepth = 48, NullValueHandling = NullValueHandling.Ignore,
            TypeNameHandling = TypeNameHandling.None, CheckAdditionalContent = true,
            DateParseHandling = DateParseHandling.None
        };
        internal static string Json(object value) => JsonConvert.SerializeObject(value, options);
        internal static T Read<T>(string data) => JsonConvert.DeserializeObject<T>(data, options);

        internal static byte[] Pack(Parcel packet)
        {
            if(MotionWire.Handles(packet.op))return MotionWire.Pack(packet);
            byte[] data = Encoding.UTF8.GetBytes(Json(packet));
            if (data.Length > maxUncompressedBytes) throw new InvalidDataException("World snapshot too large");
            if (data.Length < 700) return data;
            using (var buf = new MemoryStream())
            {
                buf.WriteByte(0);
                using (var zip = new DeflateStream(buf, CompressionLevel.Fastest, true))
                    zip.Write(data,0,data.Length);
                byte[] bytes = buf.ToArray();
                if (bytes.Length > maxPacketBytes) throw new InvalidDataException("Packet too large");
                return bytes;
            }
        }

        internal static bool IsMotion(byte[] data) => data.Length>0 && data[0]>=MotionWire.farmers && data[0]<=MotionWire.town;

        internal static Parcel Unpack(byte[] data)
        {
            if (data.Length == 0 || data.Length > maxPacketBytes) throw new InvalidDataException();
            if (data[0] == 0)
            {
                using (var zip = new DeflateStream(new MemoryStream(data,1,data.Length-1), CompressionMode.Decompress))
                using (var buf = new MemoryStream())
                {
                    byte[] block = new byte[8192];
                    int n;
                    while ((n=zip.Read(block,0,block.Length))>0)
                    {
                        if (buf.Length + n > maxUncompressedBytes) throw new InvalidDataException();
                        buf.Write(block,0,n);
                    }
                    data=buf.ToArray();
                }
            }
            return Read<Parcel>(Encoding.UTF8.GetString(data));
        }
    }

    internal interface ILink : IDisposable
    {
        string Me { get; }
        string Owner { get; }
        void Send(string to, byte[] bytes, bool reliable);
        void Poll(Action<string,byte[]> receive);
        void Close(string peer);
    }
}
