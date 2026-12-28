using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // Splits a normal save into the shared farm and each farmer, then puts one farmer's view back together.
    internal sealed partial class Native
    {
        internal Farmer NewPlayer(string profile,int today)
        {
            var f=new Farmer();
            foreach(int i in personal) f.personal[i]=defaults[i];
            foreach(int i in npc) f.relationships[i]=Split(defaults[i],true);
            var person=JObject.Parse(defaults[player]);
            var data=JObject.Parse(profile);
            f.personal[bodyParts]=Closet.Include(f.personal[bodyParts],data[Closet.field]);
            foreach(string key in new[]{"playerName","pronouns","female","birthday","appearance"})
                if(data[key]!=null) person[key]=data[key];
            person["saveScene"]="MainScene";
            person["onTrain"]=false;
            person["energy"]=1;
            f.personal[player]=Compact(person);
            f.personal[mailbox]=letters.Arriving(today);
            f.Romance(f.personal[player]);
            return f;
        }
        internal Farm Import(string owner,string json)
        {
            var states=JsonUtility.FromJson<ISavableContainer>(json).JsonStates;
            if(states.Count!=game.objects.Count) throw new InvalidDataException("Load and save this slot in the current game first.");
            var world=new Farm{host=owner,build=Application.version,layout=Layout()};
            var f=new Farmer();
            for(int i=0;i<states.Count;i++)
            {
                states[i]=TraitRows.Import(i,states[i]);
                if(personal.Contains(i)) f.personal[i]=i==mailbox?letters.Pack(states[i]):states[i];
                else if(npc.Contains(i))
                {
                    f.relationships[i]=Split(states[i],true);
                    world.Set(i,Split(states[i],false));
                }
                else world.Set(i,states[i]);
            }
            f.personal[player]=BarnRoom(f.personal[player],states[buildings]);
            f.Romance(f.personal[player]);
            world.players.Add(owner,f);
            world.shared[chestView]=defaults[chestView];
            world.adoptions=AdoptionProgress.FromSlot(states[clock],states[player]);
            cards.Import(world);
            QuestBoard.Import(world);
            world.title=f.name+"'s Farm";
            return world;
        }
        // Some slots only have the number on the building. Keep it before the other farmers arrive.
        static string BarnRoom(string json,string placed)
        {
            var person=JObject.Parse(json);
            string room=(string)person["saveScene"];
            if(room!="Barn" && room!="Barn#-1")return json;
            var barns=JsonUtility.FromJson<PlacedBuildings.Mutable>(placed);
            int i=barns.buildingEnteredIdx;
            if(i<0 || i>=barns.buildings.Count || barns.buildings[i].type!=PlacedBuilding.Type.Barn)
                throw new InvalidDataException("Load and save this slot in the current game first.");
            person["saveScene"]=SceneController.BuildBarnSceneName(i);
            return Compact(person);
        }

        internal void Begin(AccountListCreator menu,Dictionary<int,string> rows)
        {
            if(rows.Count!=game.objects.Count) throw new InvalidDataException("Incomplete farm");
            var save=new ISavableContainer();
            returnPosition=rows[position];
            returnScene=(string)JObject.Parse(rows[player])["saveScene"];
            Closet.Arrive(rows[bodyParts]);
            for(int i=0;i<game.objects.Count;i++)
            {
                var json=i==mailbox?letters.Unpack(rows[i]):Portable(rows[i]);
                if(game.objects[i] is PlacedBuildings)
                {
                    var data=JObject.Parse(json);
                    data["buildingEnteredIdx"]=Buildings.Entered(returnScene);
                    json=Compact(data);
                }
                save.JsonStates.Add(TraitRows.ForGame(i,json));
            }
            Plugin.Current.load=JsonUtility.ToJson(save);
            menu.accounts.addAccount("Co-op",slot);
            menu.gameObject.SetActive(true);
            menu.selectGame(slot);
        }
    }
}
