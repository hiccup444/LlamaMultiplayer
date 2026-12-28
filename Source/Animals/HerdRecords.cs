using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // A saved herd, split into one piece of text per animal. Changing one leaves the rest alone.
    internal sealed class HerdRecords
    {
        const string keyList="\"animalDict\":{\"keys\":[";
        const string valueList="],\"values\":[";
        internal const string nextAnimal=",{\"animalName\":";
        const string end="]}";
        const string colors=",\"animalColors\":{";
        const string location=",\"location\":{";
        const string target=",\"target\":{";
        const string types="\"unlockedTypes\":";

        readonly List<int> ids;
        readonly Dictionary<int,string> animals;
        readonly string start;
        string finish,text,header;

        // The same few versions get compared over and over.
        static readonly HerdRecords[] recent=new HerdRecords[6];
        static int slot;

        HerdRecords(string start,List<int> ids,Dictionary<int,string> animals,string finish)
        {
            this.start=start;
            this.ids=ids;
            this.animals=animals;
            this.finish=finish;
        }

        HerdRecords(HerdRecords other)
            : this(other.start,new List<int>(other.ids),new Dictionary<int,string>(other.animals),other.finish) {header=other.header;}

        internal IReadOnlyList<int> Ids => ids;
        internal string this[int id] => animals.TryGetValue(id,out var record)?record:null;

        internal static HerdRecords Read(string json)
        {
            foreach(var known in recent)
                if(known!=null && ReferenceEquals(known.text,json))return known;
            int keys=json.IndexOf(keyList,StringComparison.Ordinal);
            if(keys<0)throw new FormatException("Missing the herd.");
            keys+=keyList.Length;
            int at=json.IndexOf(valueList,keys,StringComparison.Ordinal);
            if(at<0)throw new FormatException("Missing the animals.");
            var ids=new List<int>();
            for(int from=keys;from<at;)
            {
                int comma=json.IndexOf(',',from,at-from);
                if(comma<0)comma=at;
                ids.Add(int.Parse(json.Substring(from,comma-from),System.Globalization.CultureInfo.InvariantCulture));
                from=comma+1;
            }
            at+=valueList.Length;
            var animals=new Dictionary<int,string>(ids.Count);
            for(int i=0;i<ids.Count;i++)
            {
                bool more=i+1<ids.Count;
                int stop=more?json.IndexOf(nextAnimal,at,StringComparison.Ordinal):Close(json,at);
                if(stop<0)throw new FormatException("Missing animals.");
                animals.Add(ids[i],Clean(json.Substring(at,stop-at)));
                at=more?stop+1:stop;
            }
            if(string.CompareOrdinal(json,at,end,0,end.Length)!=0)throw new FormatException("Extra animals.");
            return Remember(new HerdRecords(json.Substring(0,keys),ids,animals,json.Substring(at)){text=json});
        }

        static HerdRecords Remember(HerdRecords herd)
        {
            recent[slot]=herd;
            slot=(slot+1)%recent.Length;
            return herd;
        }

        // Where the last animal ends. A name can have brackets in it.
        static int Close(string json,int at)
        {
            int depth=0;
            bool quoted=false;
            for(;at<json.Length;at++)
            {
                char c=json[at];
                if(quoted)
                {
                    if(c=='\\')at++;
                    else if(c=='"')quoted=false;
                }
                else if(c=='"')quoted=true;
                else if(c=='{')depth++;
                else if(c=='}' && --depth==0)return at+1;
            }
            return -1;
        }

        // The palette is a Unity reference that only means something on the PC that saved it.
        internal static string Clean(string record)
        {
            int from=record.IndexOf(colors,StringComparison.Ordinal);
            return from<0?record:record.Remove(from,record.IndexOf('}',from)+1-from);
        }

        public override string ToString() => Write(null);

        internal string Write(string incoming)
        {
            if(text!=null)return text;
            header??=start+string.Join(",",ids)+valueList;
            var pieces=new string[ids.Count==0?2:ids.Count*2+1];
            int at=0;
            pieces[at++]=header;
            for(int i=0;i<ids.Count;i++)
            {
                if(i>0)pieces[at++]=",";
                pieces[at++]=animals[ids[i]];
            }
            pieces[at]=finish;
            // Applying the herd can keep a different local position.
            text=SameText(pieces,incoming)?incoming:string.Concat(pieces);
            Remember(this);
            return text;
        }

        static bool SameText(string[] pieces,string value)
        {
            if(value==null)return false;
            int at=0;
            foreach(string part in pieces)
            {
                if(part.Length>value.Length-at || string.CompareOrdinal(value,at,part,0,part.Length)!=0)return false;
                at+=part.Length;
            }
            return at==value.Length;
        }

        internal string Types
        {
            get
            {
                int from=finish.IndexOf(types,StringComparison.Ordinal);
                if(from<0)return "[]";
                from+=types.Length;
                return finish.Substring(from,finish.IndexOf(']',from)+1-from);
            }
        }

        internal int MaxFollowing
        {
            get
            {
                const string maxFollowingKey = "\"maxFollowingAnimals\":";
                int from = finish.IndexOf(maxFollowingKey, StringComparison.Ordinal);
                if (from < 0) return 5;
                from += maxFollowingKey.Length;
                int to = from;
                while (char.IsDigit(finish[to])) to++;
                return int.Parse(finish.Substring(from, to - from));
            }
        }

        static string WithTypes(string finish,string list)
        {
            int from=finish.IndexOf(types,StringComparison.Ordinal);
            if(from<0)return finish;
            from+=types.Length;
            return finish.Remove(from,finish.IndexOf(']',from)+1-from).Insert(from,list);
        }

        // Position already travels in the nearby animal frames.
        internal static bool SameExceptMotion(string a,string b)
        {
            int left=a.IndexOf(location,StringComparison.Ordinal);
            if(left<0)return false;
            int length=left+location.Length;
            if(length>=b.Length || string.CompareOrdinal(a,0,b,0,length)!=0)return false;
            left=a.IndexOf('}',length);
            int right=b.IndexOf('}',length);
            if(left<0 || right<0)return false;
            left++;right++;
            if(string.CompareOrdinal(a,left,target,0,target.Length)==0 &&
                string.CompareOrdinal(b,right,target,0,target.Length)==0)
            {
                left=a.IndexOf('}',left);
                right=b.IndexOf('}',right);
                if(left<0 || right<0)return false;
            }
            return a.Length-left==b.Length-right && string.CompareOrdinal(a,left,b,right,a.Length-left)==0;
        }

        // Each edit is an animal before and after. Null means it wasn't there.
        internal JObject ChangesTo(HerdRecords next,int limit=int.MaxValue)
        {
            var edits=new JObject();
            foreach(int id in next.ids)
            {
                string now=next.animals[id];
                if(!animals.TryGetValue(id,out var was))edits[id.ToString()]=new JArray(null,JObject.Parse(now));
                else if(!ReferenceEquals(was,now) && was!=now && !SameExceptMotion(was,now))
                {
                    var before=JObject.Parse(was);
                    var after=JObject.Parse(now);
                    if(!JToken.DeepEquals(before,after))edits[id.ToString()]=new JArray(before,after);
                }
                if(edits.Count>limit)return null;
            }
            foreach(int id in ids)
            {
                if(next.animals.ContainsKey(id))continue;
                if(edits.Count>=limit)return null;
                edits[id.ToString()]=new JArray(JObject.Parse(animals[id]),null);
            }
            if(Types!=next.Types)edits["types"]=JArray.Parse(next.Types);
            return edits.Count>limit?null:edits;
        }

        // Null if someone else already changed one of the same animals.
        internal HerdRecords With(JObject edits)
        {
            var result=new HerdRecords(this);
            foreach(var edit in edits.Properties())
            {
                if(edit.Name=="types")
                {
                    var known=JArray.Parse(result.Types);
                    foreach(var type in (JArray)edit.Value)
                    {
                        bool found=false;
                        foreach(var t in known)found|=JToken.DeepEquals(t,type);
                        if(!found)known.Add(type);
                    }
                    result.finish=WithTypes(result.finish,Native.Compact(known));
                    continue;
                }
                int id=int.Parse(edit.Name);
                var before=edit.Value[0] as JObject;
                var after=edit.Value[1] as JObject;
                if(after!=null && (int)after["id"]!=id)return null;
                var live=result.animals.TryGetValue(id,out var record)?JObject.Parse(record):null;
                if(before==null)
                {
                    if(live!=null || after==null)return null;
                    result.Put(id,after);
                    continue;
                }
                if(live==null)return null;
                if(after==null)
                {
                    if(!SharedCare.OnlyCare(before,live))return null;
                    result.Remove(id);
                }
                else
                {
                    if(!SharedCare.Merge(live,before,after))return null;
                    result.Put(id,live);
                }
            }
            return result;
        }

        // The same animals as these edits, as they are now.
        internal string Settle(string edits)
        {
            var settled=new JObject();
            foreach(var edit in JObject.Parse(edits).Properties())
                settled[edit.Name]=edit.Name=="types"?JArray.Parse(Types):
                    new JArray(null,animals.TryGetValue(int.Parse(edit.Name),out var record)?JObject.Parse(record):null);
            return Native.Compact(settled);
        }

        // The host already settled these, so they replace whatever is here.
        internal HerdRecords Accept(JObject edits)
        {
            var result=new HerdRecords(this);
            foreach(var edit in edits.Properties())
            {
                if(edit.Name=="types")result.finish=WithTypes(result.finish,Native.Compact(edit.Value));
                else if(edit.Value[1] is JObject after)result.Put(int.Parse(edit.Name),after);
                else result.Remove(int.Parse(edit.Name));
            }
            return result;
        }

        void Put(int id,JObject record) => Put(id,Native.Compact(record));

        void Put(int id,string record)
        {
            if(!animals.ContainsKey(id))
            {
                ids.Add(id);
                header=null;
            }
            animals[id]=record;
        }

        void Remove(int id)
        {
            if(!animals.Remove(id))return;
            ids.Remove(id);
            header=null;
        }

        internal HerdRecords WithTypes(List<Type> list)
        {
            return new HerdRecords(this){finish=WithTypes(finish,"["+string.Join(",",list.ConvertAll(t=>(int)t))+"]")};
        }

        internal HerdRecords With(Dictionary<int,string> changed,List<int> gone)
        {
            var result=new HerdRecords(this);
            foreach(var pair in changed)result.Put(pair.Key,pair.Value);
            foreach(int id in gone)result.Remove(id);
            return result;
        }
    }
}
