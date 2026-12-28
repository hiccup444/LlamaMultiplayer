using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    static class SlotOutfit
    {
        static readonly string[] appearance = { "hairStyleName", "topsName", "bottomsName", "accessoryName" };
        static Func<string, object> read;

        internal static string PathFor(string save, int slot) =>
            Path.Combine(Path.GetDirectoryName(save), "Wardrobe", slot + ".json");

        static JObject Read(string path)
        {
            if (!WardrobeApi.Active) throw new InvalidOperationException("This farm needs Wardrobe API.");
            read ??= WardrobeApi.Call<Func<string, object>>("Plugin", "ReadOutfit");

            object saved;
            try { saved = read(path); }
            catch (Exception) when (File.Exists(path + ".bak"))
            {
                saved = read(path + ".bak");
            }
            return JObject.FromObject(saved);
        }

        internal static void CopyTo(string path, Dictionary<int, string> personal)
        {
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return;
            var outfit = Read(path);
            var player = JObject.Parse(personal[Native.player]);
            if ((string)outfit["owner"] != (string)player["playerName"]) return;
            Closet.Validate(outfit);

            // A change in the vanilla wardrobe takes off the old piece.
            var look = player["appearance"];
            for (int i = 0; i < appearance.Length; i++)
                if ((string)outfit["original"][i] != (string)look[appearance[i]])
                    outfit["items"][i] = null;

            personal[Native.bodyParts] = Closet.Include(personal[Native.bodyParts], outfit);
        }
    }
}
