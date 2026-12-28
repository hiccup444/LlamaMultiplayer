using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Saves
    {
        internal const string changedLayout="The game changed its save format. Update Llama Multiplayer to open this farm.";
        const int recent=5; // 1 to 5 rotate with every save
        internal const int beforeUpdate=6;
        const int firstMorning=7;
        internal const int lastBackup=9; // 7 to 9 are the last three mornings
        const int retry=5; // seconds
        const string halfWritten=".tmp";
        const string damaged=".damaged";
        readonly string folder;
        Task writing;
        long inFlight;
        internal long queued {get;private set;}
        internal long saved {get;private set;}
        Farm pending,current;
        Farm later; // waits for the morning before it to be written
        long pendingNumber,laterNumber;
        string file;
        bool morning,currentMorning;
        DateTime retryAt;
        readonly HashSet<string> broken=new HashSet<string>(); // locked, the writer uses it too
        string opened;
        volatile string onlyCopy; // a finished .tmp we opened because the main file was no good
        readonly Dictionary<string,string> missedMornings=new Dictionary<string,string>(); // their copies didn't work yet. Only the writer uses this
        internal string problem; // shown to the host once
        internal bool failing;
        internal bool Unfinished => writing!=null || pending!=null;

        internal Saves(string root)
        {
            folder=Path.Combine(root,"LlamaMultiplayer");
        }
        string PathFor(string id)
        {
            Guid.ParseExact(id,"N");
            return Path.Combine(folder,id+".farm");
        }

        internal IEnumerable<string> List(bool backups=false)
        {
            if(!Directory.Exists(folder))yield break;
            var found=new HashSet<string>();
            foreach(var path in Directory.GetFiles(folder,backups?"*.farm.?":"*.farm*").OrderByDescending(File.GetLastWriteTimeUtc))
            {
                var name=Path.GetFileName(path);
                if(backups)
                {
                    if(name.Length!=39 || name[38]<'1' || name[38]>'0'+lastBackup)continue;
                    name=name.Substring(0,37);
                }
                // An interrupted save can leave only a backup behind.
                else if(name.Length>37)name=name.Substring(0,37);
                if(name.Length!=37 || !name.EndsWith(".farm"))continue;
                var id=name.Substring(0,32);
                if(Guid.TryParseExact(id,"N",out _) && found.Add(id))yield return id;
            }
        }

        internal DateTime Written(string id,int backup) => File.GetLastWriteTime(PathFor(id)+"."+backup);

        internal static string Label(int backup,DateTime written)
        {
            string stamp=written.ToString("MMM d, HH:mm:ss");
            return backup==beforeUpdate?"Before update":backup>=firstMorning?"Morning, "+stamp:stamp;
        }

        internal void KeepOriginal(string id)
        {
            string path=PathFor(id),source=opened??path;
            if(source!=path+"."+beforeUpdate && File.Exists(source))File.Copy(source,path+"."+beforeUpdate,true);
        }

        // The load list reads every farm without opening any of them.
        internal Farm Preview(string id,string host,int backup) =>
            backup==0?Primary(PathFor(id),id,host,out _):Read(PathFor(id)+"."+backup,id,host);

        internal Farm Open(string id,string host,int backup=0)
        {
            string path=PathFor(id);
            opened=onlyCopy=null;
            if(backup==0)
            {
                var farm=Primary(path,id,host,out opened);
                if(opened==path+halfWritten)onlyCopy=opened;
                lock(broken)
                {
                    if(opened!=path && File.Exists(path))broken.Add(path);
                    else broken.Remove(path);
                }
                return farm;
            }
            var f=Read(path+"."+backup,id,host);
            f.id=Guid.NewGuid().ToString("N");
            f.source=null;
            f.title+=" (restored)";
            return f;
        }

        static Farm Read(string path,string id,string host)
        {
            var f=Wire.Read<Farm>(File.ReadAllText(path));
            if(f?.players==null || f.shared==null || f.layout==null || f.adoptions==null ||
                !f.shared.TryGetValue(Native.clock,out var clock) || string.IsNullOrEmpty(clock))
                throw new InvalidDataException("That save is incomplete.");
            if(f.id!=id || f.schema!=1 || f.host!=host)
                throw new InvalidOperationException("Wrong farm owner or save format.");
            if(!f.players.TryGetValue(host,out var owner) || owner==null)
                throw new InvalidDataException("That farm is missing its owner.");

            var days=JObject.Parse(clock)["days"];
            if(days?.Type!=JTokenType.Integer || !int.TryParse(days.ToString(),out int day) || day<0 || day==int.MaxValue)
                throw new InvalidDataException("That save is missing its day.");
            f.savedDay=day+1;
            return f;
        }

        // The last save may have been cut off by a crash or a power failure.
        static Farm Primary(string path,string id,string host,out string source,Func<string,bool> wanted=null)
        {
            source=null;
            Exception reason=null;
            foreach(string ending in new[]{"",halfWritten}.Concat(Enumerable.Range(1,recent).Select(i=>"."+i)))
            {
                if(!File.Exists(path+ending))continue;
                try
                {
                    if(wanted!=null && !wanted(path+ending))return null;
                    var f=Read(path+ending,id,host);
                    source=path+ending;
                    if(ending!="")f.recovered=File.GetLastWriteTime(source).ToString("MMM d, HH:mm:ss");
                    return f;
                }
                // Another program may only have it open for a moment. Don't go back in time for that.
                catch(Exception e) when(e is JsonException || e is InvalidDataException){reason=reason??e;}
            }
            throw reason??new FileNotFoundException("That farm's save is missing.");
        }

        internal void Queue(Farm farm,bool newDay=false)
        {
            // Only the frozen copy goes to the writer.
            var copy=farm.Freeze();
            queued++;
            if(morning && pending!=null && !newDay)
            {
                // The morning backup has to be from the morning.
                later=copy;
                laterNumber=queued;
            }
            else
            {
                pending=copy;
                pendingNumber=queued;
                morning=newDay;
                later=null;
            }
            file=PathFor(farm.id);
            Tick();
        }

        internal void Tick()
        {
            if (writing!=null)
            {
                if (!writing.IsCompleted) return;
                var finished=writing;
                writing=null;
                if(finished.IsFaulted)
                {
                    // A full disk or a virus scan shouldn't end the session. A newer save replaces this one.
                    if(currentMorning && !morning)
                    {
                        if(pending!=null){later=pending;laterNumber=pendingNumber;}
                        pending=current;
                        pendingNumber=inFlight;
                        morning=true;
                    }
                    else if(pending==null)
                    {
                        pending=current;
                        pendingNumber=inFlight;
                    }
                    retryAt=DateTime.UtcNow.AddSeconds(retry);
                    problem="Couldn't save the farm. Trying again. "+finished.Exception.GetBaseException().Message;
                }
                else saved=inFlight;
                failing=finished.IsFaulted;
                current=null;
            }
            if (pending==null || DateTime.UtcNow<retryAt) return;
            var snapshot=current=pending;
            var target=file;
            bool daily=currentMorning=morning;
            inFlight=pendingNumber;
            pending=later;
            pendingNumber=laterNumber;
            later=null;
            morning=false;
            writing=Task.Run(()=>Write(target,Wire.Json(snapshot),daily));
        }
        internal void Flush()
        {
            const int tries=4;
            const int pause=400; // milliseconds
            for(int failed=0;;)
            {
                retryAt=default;
                Tick();
                if(writing==null)
                {
                    if(pending==null)return;
                    continue;
                }
                try {writing.Wait();}
                catch(AggregateException e)
                {
                    if(++failed==tries)throw e.GetBaseException();
                    System.Threading.Thread.Sleep(pause);
                }
            }
        }
        static void Shift(string target,int first,int last)
        {
            // Fill the first gap. A save that keeps failing would push every backup out otherwise.
            int free=first;
            while(free<last && File.Exists(target+"."+free))free++;
            if(File.Exists(target+"."+free))File.Delete(target+"."+free);
            for(int i=free-1;i>=first;i--)File.Move(target+"."+i,target+"."+(i+1));
        }

        void Write(string target,string json,bool daily)
        {
            Directory.CreateDirectory(folder);
            string temp=target+halfWritten;
            lock(broken)if(broken.Contains(target))
            {
                if(File.Exists(target+damaged))File.Delete(target+damaged);
                if(File.Exists(target))File.Move(target,target+damaged);
                broken.Remove(target);
            }
            if(onlyCopy==temp)
            {
                if(!File.Exists(target) && File.Exists(temp))File.Move(temp,target);
                onlyCopy=null;
            }
            using (var stream=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                using (var writer=new StreamWriter(stream,System.Text.Encoding.UTF8,4096,true)) writer.Write(json);
                stream.Flush(true);
            }
            if(!File.Exists(target))File.Move(temp,target);
            else
            {
                Shift(target,1,recent);
                File.Replace(temp,target,target+".1");
            }
            if(daily)missedMornings[target]=json;
            if(!missedMornings.TryGetValue(target,out var missed))return;
            // The farm itself is safe by now. If this doesn't work, the next save tries the same morning again.
            try
            {
                string copy=target+".morning";
                File.WriteAllText(copy,missed);
                Shift(target,firstMorning,lastBackup);
                File.Move(copy,target+"."+firstMorning);
                missedMornings.Remove(target);
            }
            catch(Exception e) when(e is IOException || e is UnauthorizedAccessException){}
        }
    }
}
