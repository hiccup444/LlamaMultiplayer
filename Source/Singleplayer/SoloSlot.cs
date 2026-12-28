using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json;

namespace LlamaCoop
{
    internal sealed partial class Farm
    {
        // Check this before reading a whole farm off disk.
        [JsonProperty(Order = -10)] public SoloSource source;
    }

    internal sealed class SoloSource
    {
        public int slot;
        public long created;
        public string host, name, original;
    }

    internal sealed class SoloSlot
    {
        internal readonly int number;
        internal readonly string path, outfit, name;
        internal string file => Path.GetFileName(path);

        internal SoloSlot(int slot, string name = null)
        {
            number = slot;
            this.name = name;
            path = AccountListCreator.SlotFilePath(slot);
            outfit = SlotOutfit.PathFor(path, slot);
        }

        internal static string Stamp(string path)
        {
            using (var input = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(input));
        }

        internal string Stamp()
        {
            string files = Stamp(path);
            if (File.Exists(outfit)) files += ":" + Stamp(outfit);
            if (File.Exists(outfit + ".bak")) files += ":" + Stamp(outfit + ".bak");
            return files;
        }

        internal static void CopyFrom(int slot, Farm farm)
        {
            var original = new SoloSlot(slot);
            SlotOutfit.CopyTo(original.outfit, farm.players[farm.host].personal);

            // A recovered backup isn't the slot the player selected.
            if (File.Exists(original.path) && PCPlatformService.LoadSource(original.path) == original.path)
                farm.source = new SoloSource
                {
                    slot = slot, host = farm.host, name = farm.players[farm.host].name,
                    original = original.Stamp(),
                    created = File.GetCreationTimeUtc(original.path).Ticks
                };
        }
    }
}
