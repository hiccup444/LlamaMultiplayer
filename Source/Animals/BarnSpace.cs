using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // Their game already checked for room, but someone else may have used it since.
    static class BarnSpace
    {
        const int spacePerUpgrade=30; // from BuySellAnimal.BarnCapacity
        static SceneInfos sizes;
        static GenericAnimal arriving; // the host tamed it, but it only moves in once they close the message

        // Only check the move that would put this barn over its limit.
        static bool Over(int count,int more,int most) => more>0 && count<=most && count+more>most;

        // The game itself can overfill one barn when you tame or collect an animal, so a full one only matters if someone just filled it.
        internal static bool Taken(Native native,string edits,bool raced)
        {
            int growth=0;
            var moves=new Dictionary<string,int>();
            void Move(JObject animal,int by)
            {
                string home=(string)animal["home"];
                if(string.IsNullOrEmpty(home))return;
                moves.TryGetValue(home,out int count);
                moves[home]=count+by;
            }
            foreach(var edit in JObject.Parse(edits).Properties())
            {
                if(edit.Name=="types")continue;
                var before=edit.Value[0] as JObject;
                var after=edit.Value[1] as JObject;
                if((int)(before??after)["type"]==(int)Type.Fish)continue;
                if(before==null)growth++;
                if(after==null)growth--;
                // Breeding only looks at the farm's total. The babies go to their mother's barn.
                if(before==null && (int)after["age"]<0)continue;
                if(before!=null)Move(before,-1);
                if(after!=null)Move(after,1);
            }
            if(growth<=0 && !moves.Values.Any(m=>m>0))return false;
            if(!sizes)sizes=Resources.FindObjectsOfTypeAll<SceneInfos>().FirstOrDefault();
            if(!sizes)return false;
            var herd=(Animals)native.game.objects[Native.herd];
            int all=0;
            foreach(var barn in ((PlacedBuildings)native.game.objects[Native.buildings]).GetBuildings())
            {
                if(barn.type!=PlacedBuilding.Type.Barn || barn.status==PlacedBuilding.Status.WaitingBuilt)continue;
                int most=sizes.sceneDict[barn.sceneInfoId].animalMaxSize+spacePerUpgrade*barn.upgrade;
                all+=most;
                if(raced && moves.TryGetValue(barn.buildingName,out int more) && Over(herd.GetCountInBuilding(barn.buildingName,true),more,most))return true;
            }
            int kept=arriving && arriving.isActiveAndEnabled && !arriving.animalTrait.wild && !herd.animalDict.ContainsKey(arriving.animalTrait.id)?1:0;
            return Over(herd.animalDict.Values.Count(a=>a.type!=Type.Fish)+kept,growth,all);
        }

        static readonly string[] binUpgrades={"binUpgradeWater_","binUpgradeFood_"}; // followed by the barn's name

        // Animals and bin upgrades go by the barn's name. Someone can rename it while someone else moves an animal in.
        internal static bool Renamed(Native native,string animals,string buildings,string flags)
        {
            var barns=new HashSet<string>(((PlacedBuildings)native.game.objects[Native.buildings]).GetBuildings()
                .Where(b=>b.type==PlacedBuilding.Type.Barn).Select(b=>b.buildingName));
            if(barns.Count==0)return false;
            var moves=animals==null?new JObject():JObject.Parse(animals);
            var bought=flags==null?new JObject():JObject.Parse(flags);
            var old=new HashSet<string>();
            if(buildings!=null)
                foreach(var edit in JObject.Parse(buildings).Properties())
                {
                    string before=(string)(edit.Value[0] as JObject)?["buildingName"],after=(string)(edit.Value[1] as JObject)?["buildingName"];
                    if(before!=null && before!=after && barns.Remove(before))old.Add(before);
                    if(after!=null)barns.Add(after);
                }
            foreach(var edit in moves.Properties())
            {
                if(edit.Name=="types" || !(edit.Value[1] is JObject animal) || (int)animal["type"]==(int)Type.Fish)continue;
                string home=(string)animal["home"];
                if(!string.IsNullOrEmpty(home) && home!=(string)(edit.Value[0] as JObject)?["home"] && !barns.Contains(home))return true;
            }
            foreach(var edit in bought.Properties())
            {
                string kind=binUpgrades.FirstOrDefault(edit.Name.StartsWith);
                // These turn false once they're bought.
                if(kind!=null && edit.Value[1] is JObject upgrade && !(bool)upgrade["value"] && !barns.Contains(edit.Name.Substring(kind.Length)))return true;
            }
            if(old.Count==0)return false;
            // Whoever renamed it didn't know about these yet.
            var owned=(ObjectRetrievalStatuses)native.game.objects[Native.flags];
            return ((Animals)native.game.objects[Native.herd]).animalDict.Values.Any(a=>
                    a.type!=Type.Fish && old.Contains(a.home) && moves[a.id.ToString()]==null) ||
                old.Any(name=>binUpgrades.Any(kind=>bought[kind+name]==null && owned.HasStatus(kind+name) && !owned.GetStatus(kind+name)));
        }

        // Animals whose barn is missing get a new one whenever an area loads. The host's PC does it for everyone.
        [HarmonyPatch(typeof(BuySellAnimal),"RepairBarnHomes")]
        static class Homeless
        {
            static bool Prefix() => Plugin.Current?.Hosting!=false;
        }

        // Someone may have filled it during the game or while the question was open.
        [HarmonyPatch(typeof(GenericAnimal),"setAnimalTamed")]
        [HarmonyPriority(Priority.First)]
        static class RoomForOneMore
        {
            static bool Prefix(GenericAnimal __instance,CanvasController ___canvasController)
            {
                var s=Plugin.Current;
                var animal=__instance.animalTrait;
                if(s==null || !s.running || animal.type==Type.Fish)return true;
                var shop=Native.Find<BuySellAnimal>();
                if(shop.CanBuyAnimal() || ((ObjectRetrievalStatuses)s.native.game.objects[Native.flags]).GetStatus("startingSceneBarn"))
                {
                    if(s.Hosting)arriving=__instance;
                    return true;
                }
                ___canvasController.initiateNotification(shop.BarnFullMessage());
                s.ReturnCake(animal.id);
                return false;
            }
        }
    }
}
