using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace LlamaCoop
{
    // Only keep what the host sent this player. The farm file stays on the host.
    internal sealed class Visit
    {
        const int mark=16;
        const int entry=1+mark;
        const int recent=8;
        static Task writing=Task.CompletedTask;
        readonly string owner,guest,version,folder;
        readonly Task<Parcel> reading;
        Parcel last;

        internal Visit(string root,string owner,string guest,string wardrobe=null)
        {
            this.owner=owner;
            this.guest=guest;
            version=wardrobe==null?Wire.Version:Wire.Version+"/"+wardrobe;
            folder=Path.Combine(root,"LlamaMultiplayer","Visited");
            reading=writing.ContinueWith(_=>Read(),TaskScheduler.Default);
        }

        // The last farm we joined with this friend. Switching farms costs a full download.
        string FileName()
        {
            using(var hash=SHA256.Create())
            {
                byte[] id=hash.ComputeHash(Encoding.UTF8.GetBytes(owner+"\n"+guest));
                return Path.Combine(folder,BitConverter.ToString(id,0,16).Replace("-","")+".view");
            }
        }

        Parcel Read()
        {
            try
            {
                var file=new FileInfo(FileName());
                if (!file.Exists || file.Length <= 0 || file.Length > Wire.maxPacketBytes) return null;
                var copy=Wire.Unpack(File.ReadAllBytes(file.FullName));
                if(copy.op!="visit" || copy.version!=version || copy.key!=owner || copy.name!=guest ||
                    !Guid.TryParseExact(copy.item,"N",out _) || copy.rows==null || copy.rows.Count>256)return null;
                copy.kept=Describe(copy.rows);
                return copy;
            }
            catch(Exception){return null;} // A bad copy just means we ask for everything.
        }

        internal bool Ready=>reading.IsCompleted;

        internal void Offer(Parcel hello)
        {
            if(!Ready)return;
            last=reading.Result;
            if(last==null)return;
            hello.item=last.item;
            hello.kept=last.kept;
        }

        // Revisions can repeat after the host restores a backup. Compare the actual rows.
        internal static byte[] Describe(Dictionary<int,string> rows)
        {
            var list=new List<byte>(rows.Count*entry);
            using(var hash=SHA256.Create())
                foreach(var pair in rows)
                {
                    if(!Keep(pair.Key,pair.Value))continue;
                    byte[] digest=hash.ComputeHash(Encoding.UTF8.GetBytes(pair.Value));
                    list.Add((byte)pair.Key);
                    for(int i=0;i<mark;i++)list.Add(digest[i]);
                }
            return list.ToArray();
        }

        static bool Keep(int row,string text)=>row>=0 && row<=byte.MaxValue && text!=null && text.Length>=128;

        internal static void Compare(Parcel welcome,Parcel hello,string before=null)
        {
            byte[] known=hello?.kept;
            if(known==null || known.Length==0 || known.Length>256*entry || known.Length%entry!=0 ||
                string.IsNullOrEmpty(welcome.item) || welcome.item!=hello.item)return;

            var seen=new bool[256];
            var same=new List<byte>();
            bool updateHerd=false;
            using(var hash=SHA256.Create())
                for(int i=0;i<known.Length;i+=entry)
                {
                    byte row=known[i];
                    if(seen[row])return;
                    seen[row]=true;
                    if(!welcome.rows.TryGetValue(row,out var text) || !Keep(row,text))continue;
                    if(row==Native.herd && before!=null && before!=text && Matches(hash,before,known,i+1))
                        updateHerd=true;
                    else if(Matches(hash,text,known,i+1))same.Add(row);
                }
            if(updateHerd)
            {
                welcome.herd=HerdUpdate.Between(before,welcome.rows[Native.herd]);
                if(welcome.herd!=null)welcome.rows.Remove(Native.herd);
            }
            if(same.Count==0)return;
            welcome.kept=same.ToArray();
            foreach(int row in same)welcome.rows.Remove(row);
        }

        static bool Matches(HashAlgorithm hash,string text,byte[] known,int at)
        {
            byte[] digest=hash.ComputeHash(Encoding.UTF8.GetBytes(text));
            for(int i=0;i<mark;i++)if(known[at+i]!=digest[i])return false;
            return true;
        }

        internal static void Fill(Parcel welcome,Parcel last)
        {
            if(welcome.kept==null && welcome.herd==null)return;
            if(last==null || last.item!=welcome.item)throw new InvalidDataException("Unknown farm.");
            if(welcome.kept!=null)
                foreach(int row in welcome.kept)welcome.rows.Add(row,last.rows[row]);
            if(welcome.herd!=null)
                welcome.rows.Add(Native.herd,welcome.herd.Apply(last.rows[Native.herd]));
        }

        internal void Restore(Parcel welcome)
        {
            Fill(welcome,last);
            if(!Guid.TryParseExact(welcome.item,"N",out _))return;
            var copy=new Parcel{op="visit",version=version,key=owner,name=guest,item=welcome.item,
                rows=welcome.rows.Where(p=>Keep(p.Key,p.Value)).ToDictionary(p=>p.Key,p=>p.Value)};
            writing=writing.ContinueWith(_=>Save(copy),TaskScheduler.Default);
        }

        void Save(Parcel copy)
        {
            try
            {
                byte[] bytes=Wire.Pack(copy);
                Directory.CreateDirectory(folder);
                string path=FileName();
                string temp=path+".tmp";
                File.WriteAllBytes(temp,bytes);
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
                var files=new DirectoryInfo(folder).GetFiles("*.view")
                    .Where(f=>Guid.TryParseExact(Path.GetFileNameWithoutExtension(f.Name),"N",out _));
                foreach(var file in files.OrderByDescending(f=>f.LastWriteTimeUtc).Skip(recent))
                    file.Delete();
            }
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
            {
                // A full disk shouldn't stop someone joining.
            }
        }
    }
}
