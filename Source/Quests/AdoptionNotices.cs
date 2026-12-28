using HarmonyLib;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        internal ItemAlert adoptionNotices;

        internal void HoldAdoptionNotices(ItemAlert alert)
        {
            if(!alert || alert==adoptionNotices)return;
            adoptionNotices=alert;

            // There's sometimes a line still fading when we say goodbye.
            foreach(var line in alert.text)
                if(line)line.gameObject.SetActive(false);
        }

        internal void ShowAdoptionNotices()
        {
            var alert=adoptionNotices;
            adoptionNotices=null;
            if(alert)AdoptionNotices.Show(alert);
        }
    }

    // The to-do list pays out while the adopter is still talking. Let the game queue those lines.
    [HarmonyPatch(typeof(ItemAlert),"PromotePending")]
    static class AdoptionNotices
    {
        static bool Prefix(ItemAlert __instance) => Plugin.Current?.adoptionNotices!=__instance;

        internal static void Show(ItemAlert alert) =>
            AccessTools.Method(typeof(ItemAlert),"PromotePending").Invoke(alert,null);
    }

    // The to-do list already announces the milestone. Polling in the middle adds it twice.
    [HarmonyPatch(typeof(QuestProgressAlert),"Update")]
    static class AdoptionProgressNotice
    {
        static bool Prefix() => !Plugin.Current?.adoptionNotices;
    }
}
