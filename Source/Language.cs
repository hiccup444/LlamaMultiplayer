using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // the host and guest can use different languages
    static class Language
    {
        const int mostKept=400; // countdowns add a new text every second
        static readonly string[] columns={"   |   "," | "};
        static readonly string[] joints={"  (","   "};
        static readonly Regex sentence=new Regex(@"(?<=[.!?]) (?=[A-Z0-9])");
        static readonly Dictionary<string,string> shown=new Dictionary<string,string>(),exact=new Dictionary<string,string>();
        static readonly List<(Regex english,string theirs)> patterns=new List<(Regex,string)>();
        static readonly List<(Regex english,string theirs)> lists=new List<(Regex,string)>(); // "{0}, {1}" fits almost anything
        static string space; // between sentences
        static Locale? loaded;

        internal static string Say(string text)
        {
            if(string.IsNullOrEmpty(text))return text;
            var now=Loc.CurrentLocale;
            if(now!=loaded)Load(now);
            if(now==Locale.En || Name(text))return text;
            if(shown.TryGetValue(text,out var known))return known;
            if(shown.Count>=mostKept)shown.Clear();
            return shown[text]=Translate(text);
        }

        // Someone could be called Host.
        static bool Name(string text) => Plugin.Current?.people.Values.Any(p=>p.name==text)==true;

        static string Translate(string text)
        {
            // Keep the player name out of the house title on the same row.
            foreach(string gap in columns)
            {
                int split=text.IndexOf(gap,StringComparison.Ordinal);
                if(split>0)return Say(text.Substring(0,split))+gap+Say(text.Substring(split+gap.Length));
            }
            if(Find(text,out var found))return found;
            if(text.IndexOf('\n')>=0)return string.Join("\n",text.Split('\n').Select(Translate));
            foreach(string joint in joints)
            {
                int at=text.IndexOf(joint,StringComparison.Ordinal);
                if(at>0)return Translate(text.Substring(0,at))+joint+Translate(text.Substring(at+joint.Length));
            }
            var parts=sentence.Split(text);
            if(parts.Length>1)return string.Join(space,parts.Select(Translate));
            if(Find(text,lists,out found))return found;
            return text;
        }

        static bool Find(string text,out string found)
        {
            if(exact.TryGetValue(text,out found))return true;
            return Find(text,patterns,out found);
        }

        static bool Find(string text,List<(Regex english,string theirs)> among,out string found)
        {
            found=null;
            foreach(var (english,theirs) in among)
            {
                var match=english.Match(text);
                if(!match.Success)continue;
                var parts=new object[match.Groups.Count-1];
                for(int i=0;i<parts.Length;i++)
                {
                    string part=match.Groups[i+1].Value;
                    parts[i]=!Name(part) && (Find(part,out var inner) || Find(part,lists,out inner))?inner:part;
                }
                found=string.Format(theirs,parts);
                return true;
            }
            return false;
        }

        static void Load(Locale locale)
        {
            loaded=locale;
            shown.Clear();exact.Clear();patterns.Clear();lists.Clear();
            space=locale==Locale.Zh || locale==Locale.ZhHant || locale==Locale.Ja?"":" ";
            if(locale==Locale.En)return;
            var longFirst=new List<(string english,string theirs)>();
            foreach(var line in Lines(locale.ToCsvColumn()))
                if(line.english.Contains("{0}"))longFirst.Add(line);
                else exact[line.english]=line.theirs;
            // "Joined {0}" would also take "Joined {0} on floor {1}".
            foreach(var line in longFirst.OrderByDescending(l=>l.english.Length))
                (Loose(line.english)?lists:patterns).Add((new Regex("^"+Regex.Replace(Regex.Escape(line.english),@"\\\{\d}","(.+?)")+"$",RegexOptions.CultureInvariant),line.theirs));
        }

        static bool Loose(string english) => english.Length<=12 && english.StartsWith("{0}") && english.EndsWith("{1}") || english=="{0} others";

        internal static IEnumerable<(string english,string theirs)> Lines(string language)
        {
            using var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("Languages."+language);
            if(file==null)yield break;
            using var read=new StreamReader(file,Encoding.UTF8);
            for(string line;(line=read.ReadLine())!=null;)
            {
                int at=line.IndexOf(" = ",StringComparison.Ordinal);
                if(at>0)yield return (line.Substring(0,at),line.Substring(at+3));
            }
        }
    }
}
