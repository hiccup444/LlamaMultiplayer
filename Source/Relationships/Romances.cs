using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;

namespace LlamaCoop
{
    internal sealed partial class Farm
    {
        // What a townsperson's page says about the farmers, by who they are.
        internal Dictionary<int,string> Romances()
        {
            var lines=new Dictionary<int,string>();
            void Add(int npc,string how,string name)
            {
                if(npc<0)return;
                if(!lines.TryGetValue(npc,out var line))lines[npc]=how+name;
                // Everyone they're dating goes on one line.
                else lines[npc]=line.Contains(how)?line+", "+name:line+"\n"+how+name;
            }
            foreach(var f in players.Values)Add(f.spouse,"Married to ",f.name);
            foreach(var f in players.Values)Add(f.fiance,"Engaged to ",f.name);
            foreach(var f in players.Values)
                foreach(int npc in f.dates)
                    if(npc!=f.spouse && npc!=f.fiance)Add(npc,"Dating ",f.name);
            return lines;
        }
    }

    internal sealed partial class Session
    {
        internal Dictionary<int,string> romances=new Dictionary<int,string>();
        static readonly System.Reflection.MethodInfo redraw=AccessTools.Method(typeof(PlayerInformation),"RefreshShownCharacter");

        void ShowRomances(Dictionary<int,string> next)
        {
            bool same=next.Count==romances.Count && next.All(p=>romances.TryGetValue(p.Key,out var line) && line==p.Value);
            romances=next;
            var book=same || !hero || !hero.playerMenu?null:hero.playerMenu.GetComponent<PlayerInformation>();
            if(book && book.isActiveAndEnabled)redraw.Invoke(book,null);
        }
    }

    [HarmonyPatch(typeof(PlayerInformation),"ShowCharacterDetails")]
    static class RomancePage
    {
        static void Postfix(CharacterInfo selectedCharacter,TextMeshProUGUI ___selectedCharacterDescription)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || !___selectedCharacterDescription || !s.romances.TryGetValue(selectedCharacter.id,out var line))return;
            ___selectedCharacterDescription.text="<noparse>"+Language.Say(line).Replace("<"," ")+"</noparse>\n \n"+___selectedCharacterDescription.text;
        }
    }
}
