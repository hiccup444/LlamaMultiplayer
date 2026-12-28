using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Only sent when joining. Two packs can have the same name and different artwork.
    internal sealed class PackList
    {
        public string version;
        public Dictionary<string,string> packs=new Dictionary<string,string>();
        public Dictionary<string,string> names=new Dictionary<string,string>();
        public int animals,requests;

        internal static string Difference(PackList host,PackList guest)
        {
            if(host==null)return guest==null?null:"Disable Wardrobe API to join this farm.";
            if(guest==null || host.version!=guest.version)return $"This farm needs Wardrobe API {host.version}.";
            var changes=new List<string>();
            foreach(var pair in host.packs)
            {
                string name=host.names[pair.Key];
                if(!guest.packs.TryGetValue(pair.Key,out var same))changes.Add($"Install the Wardrobe pack {name}.");
                else if(same!=pair.Value)changes.Add($"Your copy of {name} differs from the host's.");
            }
            foreach(string extra in guest.packs.Keys)
                if(!host.packs.ContainsKey(extra))
                    changes.Add($"Disable the extra Wardrobe pack {guest.names[extra]}.");

            // A download can install more than one pack.
            if(changes.Count==0)return null;
            string notice=string.Join("\n",changes.Take(3));
            return changes.Count>3?notice+$"  (+{changes.Count-3})":notice;
        }

        internal string CacheKey => version+string.Concat(packs.Select(p=>"/"+p.Key+"="+p.Value));

        internal static PackList Read(string version)
        {
            var result=new PackList {version=version};
            var groups=new SortedDictionary<string,SortedDictionary<string,string>>(StringComparer.Ordinal);
            var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var path=WardrobeApi.Field("SheetFile","path");
            var sheet=WardrobeApi.Field("Piece","sheet");
            var image=WardrobeApi.Field("Trait","sheet");
            var definition=WardrobeApi.Field("Piece","definition");
            var packName=WardrobeApi.Field("Trait","packName");
            var labels=(IDictionary)WardrobeApi.Field("Registration","packs").GetValue(null);
            var label=WardrobeApi.Field("Pack","name");

            using var hash=SHA256.Create();
            string Digest(string value)=>Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(value)));
            string Image(string file)
            {
                if(!files.TryGetValue(file,out var code))
                {
                    using var stream=File.OpenRead(file);
                    files[file]=code=Convert.ToBase64String(hash.ComputeHash(stream));
                }
                return code;
            }
            void Include(string key,string id,string name,JObject data,object art)
            {
                if(!groups.TryGetValue(id,out var group))
                {
                    groups[id]=group=new SortedDictionary<string,string>(StringComparer.Ordinal);
                    result.names[id]=string.IsNullOrWhiteSpace(name)?id:name;
                }
                var text=new StringBuilder(Native.Compact(data));
                if(art!=null)
                {
                    string file=(string)path.GetValue(art);
                    text.Append(Image(file));
                    foreach(var field in data.Descendants().OfType<JProperty>())
                    {
                        if(field.Name!="texture" && field.Name!="mask" && field.Name!="back" && field.Name!="dyeMask")continue;
                        if(field.Value.Type!=JTokenType.String)continue;
                        var png=(string)field.Value;
                        if(!png.EndsWith(".png",StringComparison.OrdinalIgnoreCase) || Path.GetFileName(png)!=png)continue;
                        text.Append(Image(Path.Combine(Path.GetDirectoryName(file),png)));
                    }
                }
                group[key]=Digest(text.ToString());
            }

            foreach(DictionaryEntry pair in WardrobeApi.pieces)
            {
                var key=(string)pair.Key;
                string id=key.Substring("wardrobe:".Length).Split('/')[0];
                var pack=labels[id];
                Include(key,id,pack==null?id:(string)label.GetValue(pack),JObject.FromObject(definition.GetValue(pair.Value)),sheet.GetValue(pair.Value));
            }
            foreach(DictionaryEntry pair in WardrobeApi.traits)
            {
                string key=(string)pair.Key;
                Include(key,key.Split('/')[0],(string)packName.GetValue(pair.Value),JObject.FromObject(pair.Value),image.GetValue(pair.Value));
            }
            foreach(var group in groups)
                result.packs[group.Key]=Digest(string.Join("\n",group.Value.Select(p=>p.Key+"="+p.Value)));
            return result;
        }
    }
}
