using HarmonyLib;

namespace LlamaCoop
{
    // Let visitors see who this is without offering to take somebody else's child home.
    [HarmonyPatch(typeof(Children),"Start")]
    static class Classmate
    {
        internal const int first=1000;
        internal static bool Visiting(Children kid)=>Plugin.Current?.homes!=null && kid.info &&
            kid.info.id>=first;

        static void Postfix(Children __instance)
        {
            if(!Visiting(__instance))return;
            __instance.name="Visiting "+__instance.info.m.name;
            if(__instance.TryGetComponent(out InteractableEntity prompt))
                prompt.secondaryAvailabilityCheck=()=>false;
        }

        // Visitors aren't in the saved character group. Swallow records their arrival on the actor.
        [HarmonyPatch(typeof(BuildingTransition),"OnCharWillEnterSceneTransition")]
        static class SchoolDoor
        {
            static bool Prefix(SceneTransition.OnEntityWillEnterSceneTransitionEventArgs args)
            {
                return !args.entity.TryGetComponent(out Children kid) || !Visiting(kid);
            }
        }

        [HarmonyPatch(typeof(Children),"OnPlayerInteract")]
        static class Meet
        {
            static bool Prefix(Children __instance)
            {
                if(!Visiting(__instance) || ((ChildrenInfo)__instance.info).GetAgeGroup()==ChildrenInfo.AgeGroup.Baby)return true;
                if(!__instance.DialogueManager.activeInHierarchy && !Plugin.Current.GameMenu.open)
                {
                    __instance.conversation=true;
                    __instance.OpenMenu();
                }
                return false;
            }
        }

        [HarmonyPatch(typeof(CharacterInformation),"SetUp")]
        static class Details
        {
            static void Postfix(CharacterInformation __instance)
            {
                var actor=__instance.characterGO;
                if(!actor || !actor.TryGetComponent(out Children kid) || !Visiting(kid))return;
                __instance.follow.SetActive(false);
                var family=Plugin.Current.visitingKids.Find(kid.info.id);
                __instance.friendship.text=family==null?"":Homes.Name(family.door)?.Replace("<"," ");
            }
        }

        [HarmonyPatch(typeof(Children),"OnPlayerTalkShortcut")]
        static class Shortcut
        {
            static bool Prefix(Children __instance)=>!Visiting(__instance);
        }
    }
}
