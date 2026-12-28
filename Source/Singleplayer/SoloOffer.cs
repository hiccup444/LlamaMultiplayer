using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed class SoloOffer
    {
        internal Farm farm;
        internal string path,stamp,original;
        internal bool skipNewer, needsUpdate;

        internal string Question(string build)
        {
            if(needsUpdate)return Saves.changedLayout;
            if(farm==null)return "The co-op save couldn't be opened.\nCheck backups in Multiplayer > Host > Load world.";
            string text=$"The co-op save opens {farm.title} offline.";
            text+=skipNewer?"\nA newer co-op save couldn't be opened.":"\nProgress stays on the save you choose.";
            if(farm.recovered!=null)text+=$"\nThe last save was damaged. This is the one from {farm.recovered}.";
            else if(!skipNewer)text+="\nFriends can join again when you host.";
            if(farm.build!=build)text+="\nGame updated. We'll back up the co-op save first.";
            return text;
        }
    }

    internal sealed partial class Saves
    {
        static SoloSource Source(string path)
        {
            using(var file=File.OpenText(path))
            using(var reader=new JsonTextReader(file))
            {
                if(!reader.Read() || reader.TokenType!=JsonToken.StartObject || !reader.Read())
                    throw new InvalidDataException("That save is incomplete.");
                if(reader.TokenType!=JsonToken.PropertyName || (string)reader.Value!="source")return null;
                if(!reader.Read())throw new InvalidDataException("That save is incomplete.");
                if(reader.TokenType==JsonToken.Null)return null;
                return JObject.Load(reader).ToObject<SoloSource>();
            }
        }

        internal bool StillCurrent(SoloSlot slot,SoloOffer offer)
        {
            if(offer.original!=slot.Stamp() || offer.stamp!=SoloSlot.Stamp(offer.path))return false;
            if(offer.farm.recovered==null)return true;

            // The main file might have been restored while the question was open.
            var farm=offer.farm;
            Primary(PathFor(farm.id),farm.id,farm.host,out var path);
            return path==offer.path;
        }

        internal SoloOffer FindCopy(SoloSlot slot,string host,string[] layout)
        {
            if(!File.Exists(slot.path))return null;
            string stamp=null;
            var created=File.GetCreationTimeUtc(slot.path).Ticks;
            SoloOffer unavailable=null;
            foreach(string id in List())
            {
                bool linked=false;
                bool Matches(string path)
                {
                    var from=Source(path);
                    if(from==null || from.slot!=slot.number || from.host!=host)return false;
                    stamp??=slot.Stamp();
                    // Saving solo changes the contents. A reused slot can even keep the old file date.
                    if(from.original!=stamp && (from.created!=created || from.name!=slot.name))return false;
                    linked=true;
                    return true;
                }

                try
                {
                    var farm=Primary(PathFor(id),id,host,out var path,Matches);
                    if(farm==null)continue;
                    if(!layout.SequenceEqual(farm.layout))
                    {
                        unavailable??=new SoloOffer{needsUpdate=true};
                        continue;
                    }
                    return new SoloOffer
                    {
                        farm=farm,path=path,stamp=SoloSlot.Stamp(path),original=stamp,
                        skipNewer=unavailable!=null
                    };
                }
                catch(Exception e) when(e is JsonException || e is IOException || e is InvalidDataException || e is InvalidOperationException || e is UnauthorizedAccessException)
                {
                    if(linked)unavailable??=new SoloOffer();
                }
            }
            return unavailable;
        }
    }
}
