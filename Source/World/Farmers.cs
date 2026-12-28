using System;
using System.Collections.Generic;
using System.Text;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    static class Farmers
    {
        internal static string Where(string area)
        {
            if(string.IsNullOrEmpty(area))return "Joining";
            switch(area)
            {
                case "MainScene":return "Town & farm";
                case "PlayerHouse":return "Farmhouse";
                case "GeeseMiniGame":return "Goose chase";
                case "Mini":return "Minigame";
                case "Building#Adoption":return "Adoption Center";
            }
            if(area.StartsWith("MoonCakeGame"))return "Mooncakes";
            if(area.StartsWith("Mini#"))return "Minigame";
            if(area.StartsWith("Forest#",StringComparison.Ordinal))
            {
                string floor=area.Substring(area.LastIndexOf('.')+1);
                return (area.StartsWith("Forest#group.")?"Group maze ":"Solo maze ")+floor;
            }
            if(Homes.Parse(area)>0)return Homes.Title(Homes.Parse(area));
            if(area.StartsWith("Barn#"))return "Barn "+area.Substring(5);
            if(area.StartsWith("Building#"))
            {
                area=area.Substring(9);
                if(Loc.TryGet("building."+area,out var name))return Loc.SubstituteNames(name);
            }
            var words=new StringBuilder();
            foreach(char c in area)
            {
                if(words.Length>0 && char.IsUpper(c))words.Append(' ');
                words.Append(c);
            }
            return words.ToString();
        }

        internal static string Activity(Member player)
        {
            if(player.watching)return "In a cutscene";
            if(player.ready)return "In bed";
            if(player.returning && player.area==null)return "Rejoining";
            if(player.talking)return "Talking";
            return null;
        }

        internal static string Status(Member player)
        {
            string activity=Activity(player);
            if(activity!=null)return activity;
            if(player.OnGreen)return "The Green";
            return Where(player.area);
        }
    }

    internal sealed partial class Session
    {
        internal string tracking;
        internal int rosterVersion;
        readonly HashSet<string> joinedBefore=new HashSet<string>();

        // We already know who's holding up a villager's route.
        void Conversations()
        {
            foreach(var pair in people)
            {
                bool talking=routes.Talking(pair.Key);
                if(pair.Value.talking==talking)continue;
                pair.Value.talking=talking;
                rosterVersion++;
            }
        }

        internal void LocateFriend(string id)
        {
            if(id==Me || !people.ContainsKey(id)){plugin.Note("That player left.");return;}
            tracking=tracking==id?null:id;
        }

        internal void PartyChanged()
        {
            rosterVersion++;
            foreach(var pair in people)
            {
                if(pair.Value.area!=null)joinedBefore.Add(pair.Key);
                pair.Value.returning=pair.Value.area==null && joinedBefore.Contains(pair.Key);
            }
            Conversations();
            if(meetup.caller!=null && !people.ContainsKey(meetup.caller))meetup.caller=null;
            if(tracking==null || people.ContainsKey(tracking))return;
            tracking=null;
            plugin.Note("The player you were following left.");
        }
    }
}
