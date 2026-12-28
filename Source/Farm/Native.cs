using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Native
    {
        internal const int slot=781268;
        internal GameSaveManager game;
        internal Player Person => (Player)game.objects[player];
        internal Inventory Bag => (Inventory)game.objects[bag];
        internal CurTime Clock => (CurTime)game.objects[clock];
        internal readonly List<int> scanOrder=new List<int>();
        internal readonly Dictionary<int,string> last=new Dictionary<int,string>();
        internal readonly HashSet<int> npc=new HashSet<int>();
        internal readonly HashSet<string> scheduleFlags=new HashSet<string>();
        internal readonly HashSet<int> personal=new HashSet<int>(Rows.For(Owner.Player));
        readonly Dictionary<int,string> defaults=new Dictionary<int,string>();
        static readonly HashSet<string> relationship=new HashSet<string>{
            "bestFriend","friendshipScore","friendshipLevelId","dateToday","presentsDaily","numTimesTalkedToday",
            "playedGenericDialogueToday","numTimesHuggedToday","hasRock","married","date","ex","jumpRopeScore","genericDialogueIdx",
            "exGenericDialogueIdx","introDialogueHasBeenSaid","seenShownOnceGenericDialogue","seenGenericDialogueForCurrFriendshipLevel",
            "seenShownOnceExGenericDialogue","seenExGenericDialogueForCurrFriendshipLevel","seenDateScenes","seenConditionalDialogue"
        };
        internal static T Find<T>() where T:Component => Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(t=>t.gameObject.scene.IsValid());
        internal static string Compact(JToken obj) => obj.ToString(Formatting.None);
        internal static string Combine(string world,string mine)
        {
            var merged=JObject.Parse(world);
            foreach(var f in JObject.Parse(mine).Properties()) if(relationship.Contains(f.Name)) merged[f.Name]=f.Value;
            return Compact(merged);
        }
        internal static string Split(string json,bool mine)
        {
            var obj=JObject.Parse(json);
            foreach(var f in obj.Properties().ToList()) if (relationship.Contains(f.Name)!=mine) f.Remove();
            return Compact(obj);
        }
        internal static GameSaveManager Manager(AccountListCreator menu)
        {
            // The title screen comes with its own save manager, which the game destroys a moment later. Use the one that stays.
            var kept=Traverse.Create(typeof(GameSaveManager)).Field<GameSaveManager>("instance").Value;
            if(kept)menu.gameSaveManager=kept.gameObject;
            else if(!menu.gameSaveManager)menu.gameSaveManager=GameObject.FindGameObjectWithTag("gameSaveManager");
            if(!menu.gameSaveManager || !menu.gameSaveManager.TryGetComponent(out GameSaveManager game))
                throw new InvalidOperationException("The save menu isn't ready yet.");
            if(game.objects.Count!=100 || !(game.objects[requests] is AdoptionRequests) || !(game.objects[jobs] is Quests) || !(game.objects[flags] is ObjectRetrievalStatuses)
                || !(game.objects[movies] is CutsceneGraph) || !(game.objects[boxes] is PlantBoxState) || !(game.objects[bag] is Inventory) || game.objects[money].name!="PlayerMoney"
                || !(game.objects[outside] is SceneInfo) || !(game.objects[mailbox] is Mailbox) || !(game.objects[player] is Player) || !(game.objects[herd] is Animals) || !(game.objects[items] is ItemState))
                throw new InvalidDataException("The game save layout changed. Co-op is disabled.");
            return game;
        }

        internal Native(AccountListCreator menu)
        {
            game=Manager(menu);
            menu.clearObjects();
            letters=new Letters((Mailbox)game.objects[mailbox]);
            for(int i=0;i<game.objects.Count;i++)
            {
                if(game.objects[i] is ChildrenInfo) personal.Add(i);
                else if(game.objects[i] is CharacterInfo info)
                {
                    npc.Add(i);
                    if(!string.IsNullOrEmpty(info.specialEventId))scheduleFlags.Add(info.specialEventId);
                }
                defaults[i]=Capture(i);
                if(i!=clock && i!=decor && i!=fixtures)scanOrder.Add(i);
            }
            // Spawn after the dyes, tree ages and storage contents arrive.
            scanOrder.Add(decor);
            scanOrder.Add(fixtures);
        }

        internal readonly Letters letters;
        readonly RequestBoard cards=new RequestBoard();
        readonly QuestBoard board=new QuestBoard();
        readonly HerdWatch watch=new HerdWatch();
        readonly HerdWatch strayWatch=new HerdWatch();
        string returnScene,returnPosition;
        HerdRecords Watch(int row,Animals pets)
        {
            if(row==herd)return watch.Read(pets);
            strayWatch.strays=Plugin.Current.strays;
            return strayWatch.Read(pets);
        }

        internal string Capture(int i)
        {
            if(i==chestView && defaults.TryGetValue(i,out var empty))return empty;
            if(i==position && returnPosition!=null)return returnPosition;
            var state=((ISavable)game.objects[i]).SavableState();
            if(state is Mailbox box)return letters.Pack(box.mailbox);
            // The barn is shared. Which one we're in isn't.
            if(state is PlacedBuildings.Mutable barns)
                state=new PlacedBuildings.Mutable{buildings=barns.buildings,buildingEnteredIdx=-1};
            if(Herd.Tracks(i) && Plugin.Current?.running==true)return Watch(i,(Animals)state).ToString();
            string json=JsonUtility.ToJson(state);
            if(i==bodyParts)return Closet.Capture(json);
            if(TraitRows.Applies(i))json=Coats.Add(json,state);
            if(i==requests)return cards.Capture(json);
            if(i==jobs)return board.Capture(json);
            if(i!=player || returnScene==null || Person.saveScene==returnScene)return json;
            var data=JObject.Parse(json);
            data["saveScene"]=returnScene;
            return Compact(data);
        }

        // Process-local Unity references never go into a live object on another PC.
        internal static string Portable(string json)
        {
            if(json.IndexOf("instanceID",StringComparison.Ordinal)<0)return json;
            var data=JObject.Parse(json);
            foreach(var node in data.Descendants().OfType<JObject>().Where(x=>x["instanceID"]!=null).ToArray())
            {
                if(node.Parent is JProperty prop)prop.Remove();
                else node["instanceID"]=0;
            }
            if(data["itemString"]!=null)data["items"]=new JObject{["keys"]=new JArray(),["values"]=new JArray()};
            return Compact(data);
        }
        // Every row is read by number, so one new row in the middle would shift the rest.
        internal string[] Layout() => game.objects.Select(o=>o.GetType().Name+" "+o.name).ToArray();

        internal bool Known(int id) => npc.Any(i=>((CharacterInfo)game.objects[i]).id==id);
        internal bool ValidLook(string json)
        {
            if(string.IsNullOrEmpty(json) || json.Length>3000)return false;
            var look=Wire.Read<Player.Appearance>(json);
            var socket=Find<PlayerGearSocket>();
            if(look==null || !socket || !socket.bodyPartManager || !socket.colors)return false;
            var parts=socket.bodyPartManager;
            return parts.GetHairStyle(look.hairStyleName) && parts.GetTops(look.topsName) && parts.GetBottoms(look.bottomsName)
                && new[]{look.hairColorId,look.topsColorId,look.bottomsColorId,look.eyeColorId,look.skinColorId,look.accessoryColorId}
                   .All(id=>socket.colors.colorDictionary.ContainsKey(id));
        }

        internal void Adoptions()
        {
            var pets=(Animals)game.objects[townPets];
            foreach(var pet in pets.animalDict.Values)
            {
                if(!pet.characterOwned || pet.status!=AnimalStatus.ADOPTED)continue;
                Remember(pet.charId,"hasAdopted",person=>person.hasAdopted=true);
            }
        }

        // Only the farmer who heard them ask knows it. After that they can ask for another pet on their own.
        void Requests()
        {
            foreach(var card in ((AdoptionRequests)game.objects[requests]).requests)
                if(card!=null)Remember(card.charId,"canAdopt",person=>person.canAdopt=true);
        }

        void Remember(int character,string field,System.Action<CharacterInfo.Mutable> set)
        {
            foreach(int i in npc)
            {
                var person=(CharacterInfo)game.objects[i];
                if(person.id!=character)continue;
                set(person.m);
                var s=Plugin.Current;
                if(s==null || !s.Hosting)return;
                var record=JObject.Parse(s.farm.shared[i]);
                if((bool?)record[field]==true)return;
                record[field]=true;
                s.farm.Set(i,Compact(record));
                return;
            }
        }

        // Walking around doesn't count as a change, so saves and new arrivals ask for it.
        internal void LocateAnimals()
        {
            watch.Read((Animals)game.objects[herd],positions:true);
            strayWatch.Read((Animals)game.objects[wildAnimals],positions:true);
        }

        internal readonly Dictionary<int,string> received=new Dictionary<int,string>();

        internal void Baseline()
        {
            last.Clear();
            for(int i=0;i<game.objects.Count;i++) last[i]=Capture(i);
            foreach(var row in received)last[row.Key]=EntryEdits.Without(row.Key,last[row.Key],row.Value);
            received.Clear();
        }
        internal void Apply(int i,string json)
        {
            if (i<0 || i>=game.objects.Count || Rows.Of(i).local) return;
            if(i==herd)
            {
                var animals=(Animals)game.objects[i];
                var walking=animals.animalDict.Values.Where(a=>a.follow).Select(a=>(a.id,love:watch.Unsent(a))).ToArray();
                try {ApplyRow(i,json);}
                finally
                {
                    foreach(var (id,love) in walking)
                        if(animals.animalDict.TryGetValue(id,out var a) && a.status==AnimalStatus.ONFARM)
                        {
                            a.follow=true;
                            watch.AddUnsent(a,love);
                        }
                }
            }
            else ApplyRow(i,json);
            if(i==townPets)Adoptions();
            if(i==requests)Requests();
        }
        void ApplyRow(int i,string json)
        {
            if(i==position){returnPosition=json;return;}
            if(i==player)returnScene=(string)JObject.Parse(json)["saveScene"];
            // An open menu can keep an animal, so each one has to stay itself.
            if(game.objects[i] is Animals pets)
            {
                bool live=Herd.Tracks(i) && Plugin.Current?.running==true;
                var before=live?Watch(i,pets):HerdRecords.Read(Capture(i));
                Herd.Apply(pets,before,HerdRecords.Read(json));
                // The shop keeps the featured breed separately.
                if(i==shopBreeds)pets.breedName=(string)JObject.Parse(json)["breedName"];
                last[i]=live?Watch(i,pets).Write(json):Capture(i);
                return;
            }
            json=Portable(json);
            var state=((ISavable)game.objects[i]).SavableState();
            var load=Rows.Of(i).load;
            if (state is CharacterInfo.Mutable person && npc.Contains(i))
            {
                if(json.Contains("\"canAdopt\":true"))person.canAdopt=true;
                // Routes and their Unity waypoints belong to this scene.
                JsonUtility.FromJsonOverwrite(Split(json,true),state);
            }
            else if(load!=null)load(this,state,json);
            else if (state is Inventory inventory)
            {
                var dictionary=inventory.itemDictionaryx;
                JsonUtility.FromJsonOverwrite(json,state);
                inventory.itemDictionaryx=dictionary;
                if (dictionary)
                {
                    inventory.UpdateInventory(dictionary);
                    inventory.currentItem=dictionary.TryGet(inventory.currentItemId);
                }
            }
            else JsonUtility.FromJsonOverwrite(json,state);
            if(i==bodyParts)Closet.Apply(json);
            last[i]=Capture(i);
        }
        internal void Locate(PlayerMovement hero,string area)
        {
            if(!hero || Plugin.Current?.Watching==true || Plugin.Current?.boarding==true || SceneTransition.transitionInProgress || string.IsNullOrEmpty(area) || !Enum.TryParse(area.Split('#')[0],out Loader.Scene scene) ||
                scene==Loader.Scene.Load || SceneController.IsMiniGameScene(scene) || scene==Loader.Scene.Forest || scene==Loader.Scene.StartingScene) return;
            // The live VectorValue may already point at the other end of a doorway.
            ReturnTo(area,hero.transform.position);
        }

        internal void ReturnTo(string area,Vector2 p)
        {
            returnScene=area;
            var data=JObject.Parse(Capture(position));
            data["initialValue"]=new JObject{["x"]=p.x,["y"]=p.y};
            returnPosition=Compact(data);
        }
    }
}
