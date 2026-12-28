using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Native
    {
        internal CharacterInfo.Mutable BlankChild(ChildrenInfo child) =>
            JsonUtility.FromJson<CharacterInfo.Mutable>(defaults[game.objects.IndexOf(child)]);
    }

    internal static class FamilyParents
    {
        static readonly AccessTools.FieldRef<ChildrenManager,List<ChildrenInfo>> children=
            AccessTools.FieldRefAccess<ChildrenManager,List<ChildrenInfo>>("children");
        static readonly Func<int,int,int> blend=AccessTools.MethodDelegate<Func<int,int,int>>(
            AccessTools.Method(typeof(ChildrenManager),"SkinBetween"));
        static readonly Func<int,int,int> wildcard=AccessTools.MethodDelegate<Func<int,int,int>>(
            AccessTools.Method(typeof(ChildrenManager),"HairWildcard"));

        internal static List<ChildrenInfo> List(ChildrenManager manager)=>children(manager);

        internal static string Create(ChildrenManager manager,Player.Appearance mine,Player.Appearance partner,int index,int today)
        {
            var s=Plugin.Current;
            if(s==null || !s.Hosting || !s.hero || !s.hero.colors || !manager || mine==null || partner==null ||
                index<0 || index>=ChildrenManager.MaxNumChildren)return null;

            ChildrenInfo child=null;
            try
            {
                // This slot might already belong to one of the host's children.
                var original=children(manager)[index];
                child=UnityEngine.Object.Instantiate(original);
                child.m=s.native.BlankChild(original);
                child.m.parentCharId=-1;
                const ChildrenInfo.AgeGroup baby=ChildrenInfo.AgeGroup.Baby;
                var p=manager.childrenPersonalities.personalityList[index];
                var schedule=manager.childrenSchedules.Get(p,baby);
                child.CreateChildCharacter(p.id,manager.childrenDialogueSpeech.Get(p,baby),
                    manager.childrenDialogueGift.Get(p,baby),manager.childrenItemPreferences.Get(p,baby),
                    schedule.Item1,schedule.Item2,today+10,mine);
                Inherit(child.m.appearance,mine,partner);
                child.TopsColorId(s.hero.colors);
                return JsonUtility.ToJson(child.m);
            }
            catch(Exception e)
            {
                s.plugin.Warn("Couldn't set up the baby",e);
                return null;
            }
            finally { if(child)UnityEngine.Object.Destroy(child); }
        }

        // Same odds as ChildrenManager, with another farmer in place of SpouseColors.
        static void Inherit(ChildrenInfo.Appearance kid,Player.Appearance a,Player.Appearance b)
        {
            int skin=RandomHelper.RandomInt(100),hair=RandomHelper.RandomInt(100);
            kid.skinColorId=skin<40?a.skinColorId:skin<80?b.skinColorId:blend(a.skinColorId,b.skinColorId);
            kid.hairColorId=hair<45?a.hairColorId:hair<90?b.hairColorId:wildcard(a.hairColorId,b.hairColorId);
            kid.eyeColorId=RandomHelper.PercentChance(50)?a.eyeColorId:b.eyeColorId;
        }
    }
}
