using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // A farmer can be the second parent even after the couple splits up.
    internal struct Parent
    {
        public string child,id,name;
        public int? birthHome;
    }

    internal sealed partial class Session
    {
        internal Dictionary<int,Parent> parents;

        internal bool SharedChild(ChildrenInfo kid)=>parents!=null && kid && parents.ContainsKey(native.game.objects.IndexOf(kid));
    }

    // Two farmers can be the parents, so there may be no NPC spouse.
    [HarmonyPatch(typeof(CharacterInfo),"IsStepKid")]
    static class StepChild
    {
        static void Postfix(ChildrenInfo kid,ref bool __result)
        {
            if(Plugin.Current?.SharedChild(kid)==true)__result=true;
        }
    }

    [HarmonyPatch]
    static class TownReactions
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CharacterInfo),"GetKidReaction");
            yield return AccessTools.Method(typeof(CharacterInfo),"GetKidFriendReaction");
        }

        static void Prefix(CharacterInfo __instance,ChildrenInfo kid,ref CharacterInfo spouse)
        {
            // Other townsfolk have a generic line without the spouse's name.
            if(spouse && spouse.id!=__instance.id && Plugin.Current?.SharedChild(kid)==true)spouse=null;
        }
    }

    // Letter 423 skips the teacher's own kids. Remarrying doesn't change their parents.
    [HarmonyPatch(typeof(EventController),"EventMail",MethodType.Getter)]
    static class SchoolMail
    {
        static void Postfix(EventController __instance,ref (int id,System.Func<bool> due)[] __result)
        {
            var s=Plugin.Current;
            if(s?.parents==null || s.native.Person.marriedCharId!=31 || !__instance.characterGroup ||
                __instance.characterGroup.Get(31)?.m.introDialogueHasBeenSaid!=true)return;
            foreach(int row in s.parents.Keys)
            {
                var kid=(ChildrenInfo)s.native.game.objects[row];
                if(kid.m.status!=CharacterInfo.LifeStatus.Born || kid.m.age<160 || kid.m.age>=180)continue;
                int i=System.Array.FindIndex(__result,m=>m.id==423);
                if(i<0)return;
                // The game keeps this list between days.
                __result=((int,System.Func<bool>)[])__result.Clone();
                __result[i]=(423,()=>true);
                return;
            }
        }
    }

    [HarmonyPatch(typeof(PlayerInformation),"ShowCharacterDetails")]
    static class FamilyPage
    {
        // The spouse's page assumes every child without an NPC parent is theirs.
        static void Prefix(PlayerInformation __instance,CharacterInfo selectedCharacter,out List<int> __state)
        {
            __state=null;
            var s=Plugin.Current;
            var me=__instance.player;
            if(s?.parents==null || selectedCharacter.id!=me.marriedCharId)return;
            __state=me.childrenCharId;
            me.childrenCharId=new List<int>(__state);
            foreach(int row in s.parents.Keys)
                if(s.native.game.objects[row] is ChildrenInfo child)me.childrenCharId.Remove(child.id);
        }

        static void Finalizer(PlayerInformation __instance,List<int> __state)
        {
            if(__state!=null)__instance.player.childrenCharId=__state;
        }

        static void Postfix(CharacterInfo selectedCharacter,TextMeshProUGUI ___selectedCharacterDescription)
        {
            var s=Plugin.Current;
            if(!(selectedCharacter is ChildrenInfo kid) || s?.parents==null || !___selectedCharacterDescription ||
                !s.parents.TryGetValue(s.native.game.objects.IndexOf(kid),out var other))return;
            var me=s.native.Person;
            string name=s.people.TryGetValue(other.id,out var player)?player.name:other.name;
            var family=new List<string>{me.playerName,name.Replace("<"," ")};
            foreach(int i in s.native.personal)
                if(s.native.game.objects[i] is ChildrenInfo sibling && sibling!=kid &&
                    sibling.m.status==CharacterInfo.LifeStatus.Born && me.childrenCharId.Contains(sibling.id))
                    family.Add(sibling.m.name);

            string text=___selectedCharacterDescription.text;
            string label="<b>"+Loc.Get("ui.family_label")+"</b> ";
            int start=text.IndexOf(label,System.StringComparison.Ordinal);
            if(start<0)return;
            int end=text.IndexOf('\n',start);
            if(end<0)return;
            ___selectedCharacterDescription.text=text.Substring(0,start+label.Length)+string.Join(", ",family)+text.Substring(end);
        }
    }
}
