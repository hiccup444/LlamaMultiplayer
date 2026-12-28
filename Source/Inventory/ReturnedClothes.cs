using System;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Iterator = BodyPartsUnlocked.Iterator;
using Part = BodyPartManager.Type;

namespace LlamaCoop
{
    static class ReturnedClothes
    {
        // A guest can change clothes before the shop hears back. The closet can't open on a locked item.
        internal static void Check(Session s)
        {
            var n = s.native;
            var unlocked = (BodyPartsUnlocked)n.game.objects[Native.bodyParts];
            var worn = n.Person.appearance;
            var before = JObject.Parse(n.last[Native.player])["appearance"].ToObject<Player.Appearance>();
            bool changed = false;

            void Restore(Part part, ref string name, ref int dye, string oldName, int oldDye)
            {
                if (string.IsNullOrEmpty(name) || unlocked.IsUnlocked(part, name)) return;
                name = oldName;
                dye = oldDye;
                changed = true;
            }

            Restore(Part.HairStyle, ref worn.hairStyleName, ref worn.hairColorId, before.hairStyleName, before.hairColorId);
            Restore(Part.Tops, ref worn.topsName, ref worn.topsColorId, before.topsName, before.topsColorId);
            Restore(Part.Bottoms, ref worn.bottomsName, ref worn.bottomsColorId, before.bottomsName, before.bottomsColorId);
            Restore(Part.Accessory, ref worn.accessoryName, ref worn.accessoryColorId, before.accessoryName, before.accessoryColorId);
            if (changed) s.Touch(Native.player);
        }

        internal static void Redraw(Session s, Action preview)
        {
            try
            {
                if (s.hero)
                {
                    s.hero.UpdateSkinColor();
                    foreach (var socket in s.hero.gearSockets)
                        if (socket && socket.isPlayer) socket.SetupAnimations();
                }
                preview?.Invoke();
            }
            catch (Exception e) { s.plugin.Warn("Couldn't refresh the farmer", e); }
        }

        static readonly AccessTools.FieldRef<Iterator, List<string>> choices =
            AccessTools.FieldRefAccess<Iterator, List<string>>("unlockedBodyPartNames");
        static readonly AccessTools.FieldRef<Iterator, int> index = AccessTools.FieldRefAccess<Iterator, int>("idx");

        internal static Action Preview(Plugin plugin)
        {
            try { return KeepPreview(); }
            catch (Exception e)
            {
                plugin.Warn("Couldn't read the changing room", e);
                return null;
            }
        }

        // Take a copy before Unity shortens the list. Reopening the whole menu loses unsaved edits.
        static Action KeepPreview()
        {
            var closet = UnityEngine.Object.FindAnyObjectByType<CharacterCreation>();
            if (!closet) return null;
            var bought = WardrobeApi.Clothes ? new HashSet<string>(Closet.owned) : null;

            Action Keep(Part part, string field, string render, Func<Player.Appearance, string> equipped)
            {
                var it = (Iterator)AccessTools.Field(typeof(CharacterCreation), field).GetValue(closet);
                if (it == null) return null;
                var names = new List<string>(choices(it));
                var selected = (uint)index(it) < names.Count ? names[index(it)] : null;

                bool Missing(string name)
                {
                    if (bought != null && WardrobeApi.pieces.Contains(name))
                        return bought.Contains(name) && !Closet.owned.Contains(name);
                    return !closet.bodyPartsUnlocked.IsUnlocked(part, name);
                }

                return () =>
                {
                    if (!closet || names.RemoveAll(Missing) == 0 || names.Count == 0) return;
                    choices(it) = names;
                    index(it) = names.IndexOf(selected);
                    if (index(it) >= 0) return;
                    index(it) = Math.Max(0, names.IndexOf(equipped(closet.player.appearance)));
                    AccessTools.Method(typeof(CharacterCreation), render).Invoke(closet, null);
                };
            }

            var refresh = Keep(Part.HairStyle, "hairstyleIt", "RenderHair", a => Closet.Equipped(0) ?? a.hairStyleName);
            refresh += Keep(Part.Tops, "topsIt", "RenderTops", a => Closet.Equipped(1) ?? a.topsName);
            refresh += Keep(Part.Bottoms, "bottomsIt", "RenderBottoms", a => Closet.Equipped(2) ?? a.bottomsName);
            refresh += Keep(Part.Accessory, "accessoriesIt", "RenderAccessories", a => Closet.Equipped(3) ?? a.accessoryName);
            return refresh;
        }
    }
}
