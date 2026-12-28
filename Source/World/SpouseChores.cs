using HarmonyLib;

namespace LlamaCoop
{
    // Any farmer's spouse can do the morning chores. They only need doing once, however many people are married.
    [HarmonyPatch(typeof(TimeController),"SpouseChores")]
    static class SpouseChores
    {
        static readonly System.Reflection.MethodInfo chores=AccessTools.Method(typeof(TimeController),"SpouseChores");
        static bool asking;

        static void Postfix(TimeController __instance,ref string __result)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || !s.Hosting || asking)return;
            var me=__instance.player;
            var status=me.married;
            int partner=me.marriedCharId;
            asking=true;
            try
            {
                foreach(var farmer in s.farm.players.Values)
                {
                    if(__result!=null)break;
                    if(farmer.spouse<0)continue;
                    me.married=MarriedStatus.Married;
                    me.marriedCharId=farmer.spouse;
                    __result=(string)chores.Invoke(__instance,null);
                }
            }
            finally
            {
                me.married=status;
                me.marriedCharId=partner;
                asking=false;
            }
            s.helper=__result;
        }
    }

    internal sealed partial class Session
    {
        internal string helper;
    }
}
