using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // The character group is saved. The scene's list of actors isn't.
    [HarmonyPatch(typeof(CharacterManager),"UpdateCharacters")]
    internal sealed class FamilyVisitors
    {
        internal Youngster[] list=Array.Empty<Youngster>();
        readonly List<(Children actor,ChildrenInfo info)> templates=new List<(Children,ChildrenInfo)>();
        static readonly Func<CharacterManager,CharacterInfo,bool> setSchedule=AccessTools.MethodDelegate<Func<CharacterManager,CharacterInfo,bool>>(
            AccessTools.Method(typeof(CharacterManager),"SetEffectiveSchedule"));
        readonly List<WalkToTown> walks=new List<WalkToTown>();
        CharacterManager town;
        bool changed;

        internal void Update(Youngster[] kids)
        {
            if(kids==null || kids.Length==0 && list.Length==0)return;
            list=kids;
            changed=true;
        }

        internal void Draw(Avatars avatars)
        {
            foreach(var walk in walks)walk.Draw(town,avatars);
        }

        internal void Clear()
        {
            foreach(var walk in walks)walk.Clear();
            walks.Clear();
            foreach(var model in templates)
            {
                if(model.actor)UnityEngine.Object.Destroy(model.actor.gameObject);
                if(model.info)UnityEngine.Object.Destroy(model.info);
            }
            templates.Clear();
            town=null;
        }

        internal void Visit(Session s)
        {
            if(!changed && (list.Length==0 || town==s.Townsfolk))return;
            if(!s.Townsfolk || !s.GameMenu || s.Watching)return;
            if(s.GameMenu.open && !(s.GameMenu.notification && s.GameMenu.notification.activeInHierarchy))return;
            s.Townsfolk.SetupCharactersInScene();
        }

        internal Youngster Mine(Session s,ChildrenInfo kid)
        {
            int row=s.native.game.objects.IndexOf(kid);
            if(row>=0)foreach(var entry in list)if(entry.Row(s.Me)==row)return entry;
            return null;
        }

        internal Youngster Find(int number)
        {
            foreach(var kid in list)if(kid.number==number)return kid;
            return null;
        }

        // Parents have the original actor. Everyone else has a visitor in the same place.
        internal int Number(Session s,ChildrenInfo info)
        {
            if(changed)return -1;
            if(info.id>=Classmate.first)return info.id;
            return Mine(s,info)?.number??-1;
        }

        internal int Actor(Session s,int number)
        {
            if(changed)return -1;
            var kid=Find(number);
            if(kid==null || kid.walking!=null)return -1;
            int row=kid.Row(s.Me);
            return row<0?number:((ChildrenInfo)s.native.game.objects[row]).id;
        }

        static void Postfix(CharacterManager __instance)
        {
            var s=Plugin.Current;
            if(s?.homes!=null && s.running)s.visitingKids.Add(s,__instance);
        }

        void Add(Session s,CharacterManager manager)
        {
            if(town!=manager || changed)
            {
                Clear();
                town=manager;
                changed=false;
                Build(s);
            }
            foreach(var kid in list)
            {
                if(kid.walking==null || kid.walking==s.Me)continue;
                int row=kid.Row(s.Me);
                if(row<0)continue;
                var local=(ChildrenInfo)s.native.game.objects[row];
                if(local.m.follow)
                {
                    local.m.follow=false;
                    s.ChildrenChanged();
                }
                CharacterManager.OverrideOwned.Remove(local.id);
                manager.characters.RemoveAll(obj=>obj.TryGetComponent(out Children c) && c.info==local);
            }
            foreach(var template in templates)
                if(!template.info.m.follow)manager.characters.Add(template.actor.gameObject);
        }

        // Half-siblings can be in a different order on the walking parent's save.
        internal static int FollowSlot(Native native,Youngster[] kids,Youngster child)
        {
            int LocalId(Youngster kid)=>((ChildrenInfo)native.game.objects[kid.Row(child.walking)]).id;
            int id=LocalId(child),slot=0;
            foreach(var other in kids)
                if(other.walking==child.walking && LocalId(other)<id)slot++;
            return slot;
        }

        void Build(Session s)
        {
            if(list.Length==0)return;
            var school=SceneLookup.One<ChildrenManager>();
            if(!school)return;
            var room=SceneLookup.One<SceneController>()?.ActiveSceneVirtualName();
            var originals=new Dictionary<CharacterInfo,Children>();
            var followers=new Dictionary<string,List<Children>>();
            foreach(Transform t in town.characterHolder.transform)
                if(t.TryGetComponent(out Children actor) && actor.info)originals[actor.info]=actor;

            foreach(var kid in list)
            {
                if(kid.walking==s.Me || kid.walking==null && kid.Row(s.Me)>=0)continue;
                var model=(ChildrenInfo)s.native.game.objects[kid.slot];
                if(!originals.TryGetValue(model,out var source))continue;
                var stage=kid.age<40?ChildrenInfo.AgeGroup.Baby:kid.age<160?ChildrenInfo.AgeGroup.Toddler:ChildrenInfo.AgeGroup.Child;
                var routine=school.childrenSchedules.Get(school.childrenPersonalities.Get(kid.personality),stage);
                if(kid.walking==null && room!=null && !routine.Item2.Exists(leg=>
                    leg.scene=="PlayerHouse"?Homes.Room(kid.door)==room:leg.scene==room))continue;

                var info=UnityEngine.Object.Instantiate(model);
                info.id=kid.number;
                info.m=s.native.BlankChild(model);
                info.m.name=kid.name;
                info.m.personality=kid.personality;
                info.m.status=CharacterInfo.LifeStatus.Born;
                info.m.age=kid.age;
                info.m.appearance=kid.look;
                info.m.follow=kid.walking!=null;
                info.defaultTravelTimes=routine.Item1;
                info.defaultPaths=routine.Item2;
                info.travelTimes=null;
                info.paths=null;
                School.Route(kid,ref info.defaultPaths,ref info.defaultTravelTimes);
                // The previous child in this slot may have lived somewhere else.
                setSchedule(town,info);
                var copy=UnityEngine.Object.Instantiate(source,town.transform,false);
                copy.gameObject.SetActive(false);
                copy.info=info;
                templates.Add((copy,info));
                if(kid.walking==null)continue;
                if(!followers.TryGetValue(kid.walking,out var siblings))
                    followers[kid.walking]=siblings=new List<Children>();
                walks.Add(new WalkToTown(kid.walking,copy,FollowSlot(s.native,list,kid),siblings));
            }
        }
    }
}
