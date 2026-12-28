using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LlamaCoop
{
    internal sealed class Find
    {
        public string item;
        public float x,y;
    }

    // Flowers, rocks and trash lying around outside. The host keeps the list for each area,
    // whoever runs the area rolls new ones, and picking one up asks the host first.
    // Butterflies stay separate because everyone chases their own.
    internal sealed class Forage
    {
        const float reach=4; // map squares
        const float patience=.5f; // seconds before asking again
        const int mostFinds=400; // in one area
        const int turnover=5; // old finds cleared to make room
        const float effort=.005f; // energy for one pickup, from Object.Pickup

        // Kept by the host. Nobody else gets the list until the first roll is in.
        sealed class Area
        {
            internal string roller;
            internal float retryAt;
            internal bool rolled;
            internal readonly Dictionary<string,Find> finds=new Dictionary<string,Find>();
        }

        sealed class Lying
        {
            internal Item item;
            internal Vector2 at;
            internal GameObject go;
            internal Vector3Int cell;
        }

        readonly Session session;
        internal Forage(Session session) {this.session=session;}

        readonly Dictionary<string,Area> areas=new Dictionary<string,Area>();

        readonly Dictionary<string,Lying> lying=new Dictionary<string,Lying>();
        readonly Dictionary<string,Find> fresh=new Dictionary<string,Find>();
        SpawnObject spawner;
        bool listed,placing,rolling;
        int visit,nextFind;
        float nextAsk;
        string wanted,asked; // about to ask, and waiting for the host
        Item expected;

        internal static bool Shared
        {
            get
            {
                switch(SceneController.ActiveSceneType())
                {
                    case Loader.Scene.MainScene: case Loader.Scene.Island: case Loader.Scene.CascadeForest:
                    case Loader.Scene.Beach: case Loader.Scene.Fields: case Loader.Scene.WaterfallCove:return true;
                    default:return false;
                }
            }
        }

        internal string Summary => string.Join(" ",lying.OrderBy(f=>f.Key,StringComparer.Ordinal).Select(f=>
            f.Key+"="+f.Value.item.Id.Replace(' ','_')+"@"+f.Value.at.x+","+f.Value.at.y+(f.Value.go?"":"/tile")));

        internal void Clear()
        {
            lying.Clear();
            fresh.Clear();
            wanted=null; // An answer can still arrive after a doorway.
            listed=false;
            visit++;
            nextAsk=0;
            // The new scene can get here first.
            if(spawner && spawner.gameObject.scene!=SceneManager.GetActiveScene())spawner=null;
        }

        internal void Check()
        {
            if(!spawner || session.simulation==null)return;
            if(!listed)
            {
                if(session.Now<nextAsk)return;
                nextAsk=session.Now+patience;
                session.AskHost(new Parcel{op="forage",area=session.area,seq=visit});
                return;
            }
            if(fresh.Count>0)Publish(false);
            if(wanted==null || session.paused || !session.BagReady())return;
            string id=wanted;
            wanted=null;
            if(!lying.TryGetValue(id,out var find))return;
            asked=id;
            expected=find.item;
            Vector2 here=session.hero.transform.position;
            session.Action(new Parcel{op="gather",area=session.area,key=id,x=find.at.x,y=find.at.y,cx=here.x,cy=here.y});
        }

        void Publish(bool first)
        {
            var update=new Parcel{op="found",area=session.area,count=first?1:0,data=Wire.Json(fresh)};
            fresh.Clear();
            session.AskHost(update);
        }

        // An empty area starts over, the same as walking back into it alone.
        internal void Arriving(string who,string area)
        {
            if(!session.people.Any(p=>p.Key!=who && p.Value.area==area))areas.Remove(area);
        }

        [FromGuest("forage")]
        void List(string who,Parcel m)
        {
            if(m.area==null || session.people[who].area!=m.area)return;
            if(!areas.TryGetValue(m.area,out var place))areas[m.area]=place=new Area();
            if(!place.rolled)
            {
                // A lost connection can take longer to notice than a walk across the whole area.
                if(place.roller!=who)
                {
                    if(place.roller!=null && session.Now<place.retryAt &&
                        session.people.TryGetValue(place.roller,out var first) && first.area==m.area)return;
                    place.roller=who;
                    place.retryAt=session.Now+5;
                }
            }
            session.Tell(who,new Parcel{op="forage",area=m.area,seq=m.seq,count=place.rolled?0:1,data=Wire.Json(place.finds)});
        }

        [FromHost("forage",needsFarm:true)]
        void Listed(Parcel m)
        {
            if(m.area!=session.area || m.seq!=visit || !spawner || listed)return;
            listed=true;
            if(m.count==1)
            {
                rolling=true;
                try {spawner.SpawnPass(true);}
                finally {rolling=false;}
                Publish(true);
                return;
            }
            Butterflies(spawner,true);
            Place(m.data,true);
        }

        [FromGuest("found")]
        void Found(string who,Parcel m)
        {
            if(m.area==null || m.data==null || session.people[who].area!=m.area || !areas.TryGetValue(m.area,out var place))return;
            var roll=Wire.Read<Dictionary<string,Find>>(m.data);
            if(m.count==1)
            {
                // We may have asked twice. Keep the first list that made it back.
                if(place.roller==null)return;
                if(place.rolled)
                {
                    var extras=roll.Keys.Where(id=>!place.finds.ContainsKey(id)).ToArray();
                    if(extras.Length>0)session.Tell(who,new Parcel{op="gathered",area=m.area,data=Wire.Json(extras)});
                    // A tile they just cleared might have been in the way of ours.
                    session.Tell(who,new Parcel{op="found",area=m.area,data=Wire.Json(place.finds)});
                    return;
                }
                place.rolled=true;
            }
            else if(!place.rolled && place.roller!=who)return;
            var added=new Dictionary<string,Find>();
            var refused=new List<string>();
            foreach(var f in roll)
            {
                if(place.finds.ContainsKey(f.Key))continue;
                if(f.Key.Length>32 || !Fits(place.finds,f.Value)){refused.Add(f.Key);continue;}
                place.finds.Add(f.Key,f.Value);
                added.Add(f.Key,f.Value);
            }
            if(refused.Count>0)session.Tell(who,new Parcel{op="gathered",area=m.area,data=Wire.Json(refused)});
            if(added.Count==0)return;
            var update=new Parcel{op="found",area=m.area,data=Wire.Json(added)};
            session.Broadcast(update,who,onlyArea:m.area);
            if(who!=session.Me && session.area==m.area)MoreFinds(update);
        }

        bool Fits(Dictionary<string,Find> finds,Find f)
        {
            if (finds.Count >= mostFinds || f == null || !Areas.ValidPoint(f.x, f.y)) return false;
            if (session.noManure && f.item == manure) return false;
            var item=Known(f.item);
            if(!item)return false;
            // A square only has room for one tile.
            return item.prefabType!=ItemPrefabType.Tile || !finds.Values.Any(o=>
                TilePlacementController.ToTilemapPos(new Vector2(o.x,o.y))==TilePlacementController.ToTilemapPos(new Vector2(f.x,f.y)) &&
                Known(o.item).prefabType==ItemPrefabType.Tile);
        }

        [FromHost("found",needsFarm:true)]
        void MoreFinds(Parcel m)
        {
            if(m.area==session.area && listed && spawner)Place(m.data,false);
        }

        Item Known(string id) => id==null?null:session.native.Bag.itemDictionaryx.TryGet(id);

        static readonly AccessTools.FieldRef<SpawnObject,bool> rolled=AccessTools.FieldRefAccess<SpawnObject,bool>("rolling");
        static readonly AccessTools.FieldRef<SpawnObject,bool> entering=AccessTools.FieldRefAccess<SpawnObject,bool>("entryPass");

        void Place(string data,bool entry)
        {
            placing=true;
            rolled(spawner)=true;
            entering(spawner)=entry;
            try
            {
                foreach(var f in Wire.Read<Dictionary<string,Find>>(data))
                {
                    var item=Known(f.Value.item);
                    if(!item || lying.ContainsKey(f.Key))continue;
                    var at=new Vector2(f.Value.x,f.Value.y);
                    int tiles=spawner.spawnedTileItems.Count;
                    Remember(f.Key,item,at,spawner.generateObject(at,item),tiles);
                }
            }
            finally
            {
                placing=false;
                rolled(spawner)=false;
                entering(spawner)=false;
            }
        }

        bool Remember(string id,Item item,Vector2 at,GameObject go,int tiles)
        {
            if(!go && spawner.spawnedTileItems.Count==tiles)return false;
            lying[id]=new Lying{item=item,at=at,go=go,
                cell=go?default(Vector3Int):spawner.spawnedTileItems[spawner.spawnedTileItems.Count-1].tilemapPosition};
            return true;
        }

        void Share(Item item,Vector2 at,GameObject go,int tiles)
        {
            // Don't reuse a pickup number if the area changes hands.
            if(!session.people.TryGetValue(session.Me,out var finder))return;
            string id=finder.number.ToString("x")+"."+(++nextFind).ToString("x");
            if(Remember(id,item,at,go,tiles))fresh[id]=new Find{item=item.Id,x=at.x,y=at.y};
        }

        // Returns true when the game should go ahead by itself.
        bool Take(string id)
        {
            if(id==null)return true;
            if(wanted!=null || asked!=null || fresh.ContainsKey(id))return false;
            // Let the game explain a full bag.
            if(!spawner.buySellAnimal.GetComponent<BuySellAnimal>().CanAddItem(lying[id].item))return true;
            wanted=id;
            return false;
        }

        // The item goes into the bag the host keeps, so a lost connection can't lose it or copy it.
        internal string Give(string who,Parcel m,Parcel answer)
        {
            const string failed="Couldn't pick that up.";
            var actor=session.people[who];
            if(actor.watching || session.Busy || m.area==null || m.key==null || actor.area!=m.area ||
                !areas.TryGetValue(m.area,out var place))return failed;
            if(!place.finds.TryGetValue(m.key,out var find))
            {
                answer.data=m.key;
                return "Someone else picked that up.";
            }
            m.x=find.x;m.y=find.y;
            var farmer=session.farm.players[who];
            var bag=new Backpack(farmer.personal[Native.bag]);
            if(!Session.InReach(m,reach) || !bag.Add(new Loot{item=find.item,quantity=1}) || !bag.Fits(session.native))return failed;
            place.finds.Remove(m.key);
            answer.data=m.key;
            answer.rows[Native.bag]=farmer.personal[Native.bag]=bag.ToString();
            var gone=new Parcel{op="gathered",area=m.area,data=Wire.Json(new[]{m.key})};
            session.Broadcast(gone,who,onlyArea:m.area);
            if(who!=session.Me && session.area==m.area)Gathered(gone);
            return null;
        }

        internal void CollectHarvest(string item)
        {
            var crop = session.native.Bag.itemDictionaryx.TryGet(item);
            if (crop) Celebrate(crop, false);
        }

        internal void Answered(Parcel m)
        {
            string id=asked;
            asked=null;
            if(id==null || m.data!=id)return;
            if(lying.TryGetValue(id,out var find))Remove(id,find);
            if(m.name==null)Celebrate(expected,true);
        }

        // The host already put it in the bag.
        void Celebrate(Item item, bool tiring)
        {
            var player=(Player)session.native.game.objects[Native.player];
            TimeController.QueueMooncakeNote(player,item);
            if(!item.pickedUpAtLeastOnce)
            {
                player.AddCollected(item.Id);
                item.pickedUpAtLeastOnce=true;
            }
            if(tiring && session.hero && !session.hero.invincible)session.hero.UpdateEnergyBar(effort);
            var shop=Native.Find<BuySellAnimal>();
            if(!shop)return;
            shop.TypeSound();
            shop.itemAlert.GetComponent<ItemAlert>().startItemAlert(item);
        }

        [FromHost("gathered",needsFarm:true)]
        void Gathered(Parcel m)
        {
            if(m.area!=session.area || !spawner)return;
            foreach(string id in Wire.Read<string[]>(m.data))
                if(id!=asked && lying.TryGetValue(id,out var find))Remove(id,find);
        }

        void Remove(string id,Lying find)
        {
            lying.Remove(id);
            if(!find.go){spawner.RemoveTile(find.cell);return;}
            spawner.rolledPickups.Remove(find.go);
            spawner.spawnedObjects.Remove(find.go);
            UnityEngine.Object.Destroy(find.go);
        }

        // The game only looks at its own farmer here. Nothing should vanish next to the others either.
        void MakeRoom(float distance)
        {
            var old=lying.Where(f=>f.Key!=wanted && f.Key!=asked && !fresh.ContainsKey(f.Key) && !session.people.Values.Any(p=>p.area==session.area && p.Positioned &&
                p.Near(f.Value.at.x,f.Value.at.y,distance))).ToArray();
            var clear=old.Where(f=>f.Value.go).Take(turnover).Concat(old.Where(f=>!f.Value.go).Take(turnover)).ToArray();
            if(clear.Length==0)return;
            foreach(var f in clear)Remove(f.Key,f.Value);
            session.AskHost(new Parcel{op="tidy",area=session.area,epoch=session.epoch,data=Wire.Json(clear.Select(f=>f.Key))});
        }

        [FromGuest("tidy")]
        void Tidy(string who,Parcel m)
        {
            if(m.area==null || m.data==null || session.people[who].area!=m.area || !areas.TryGetValue(m.area,out var place))return;
            var old=Wire.Read<string[]>(m.data);
            if(!session.Runs(who,m.area,m.epoch))
            {
                // Someone else runs the area by now, and may have kept these. They're already gone on the sender's screen.
                var kept=place.finds.Where(f=>old.Contains(f.Key)).ToDictionary(f=>f.Key,f=>f.Value);
                if(kept.Count>0)session.Tell(who,new Parcel{op="found",area=m.area,data=Wire.Json(kept)});
                return;
            }
            var gone=old.Where(place.finds.Remove).ToArray();
            if(gone.Length==0)return;
            var update=new Parcel{op="gathered",area=m.area,data=Wire.Json(gone)};
            session.Broadcast(update,who,onlyArea:m.area);
            if(who!=session.Me && session.area==m.area)Gathered(update);
        }

        const string manure="Manure";

        // On the host, for every area.
        internal void ClearManure()
        {
            foreach(var place in areas)
            {
                var gone=place.Value.finds.Where(f=>f.Value.item==manure).Select(f=>f.Key).ToArray();
                if(gone.Length==0)continue;
                foreach(string id in gone)place.Value.finds.Remove(id);
                var update=new Parcel{op="gathered",area=place.Key,data=Wire.Json(gone)};
                session.Broadcast(update,onlyArea:place.Key);
                if(session.area==place.Key)Gathered(update);
            }
        }

        void Butterflies(SpawnObject source,bool entry)
        {
            var items=source.items;
            bool trash=source.spawnGarbage;
            source.items=items.Where(i=>i is Bug).ToList();
            source.spawnGarbage=false;
            rolling=true;
            try {source.SpawnPass(entry);}
            finally
            {
                rolling=false;
                source.items=items;
                source.spawnGarbage=trash;
            }
        }

        static Forage Active => Shared?Plugin.Current?.forage:null;

        [HarmonyPatch(typeof(SpawnObject),"SpawnPass")]
        static class Roll
        {
            static bool Prefix(SpawnObject __instance,bool entry)
            {
                var f=Active;
                if(f==null || f.rolling || !entry)return true;
                f.spawner=__instance;
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnObject),"SpawnListener")]
        static class Hourly
        {
            static readonly System.Reflection.MethodInfo linger=AccessTools.Method(typeof(SpawnObject),"LingerRollAfter");
            const float lingerDelay=2.5f; // SpawnObject.lingerDelay

            static bool Prefix(SpawnObject __instance)
            {
                var f=Active;
                if(f==null || f.listed && f.session.simulation==f.session.Me)return true;
                if(__instance.wowItems.Count>0)
                    __instance.StartCoroutine((IEnumerator)linger.Invoke(__instance,new object[]{lingerDelay}));
                __instance.spawnedObjects.RemoveAll(o=>!o || !o.activeSelf);
                if(f.listed && __instance.spawnedObjects.Count<__instance.maxSpawnedObject)f.Butterflies(__instance,false);
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnObject),"MakeRoom")]
        static class Turnover
        {
            static bool Prefix(float ___spawnPuffMaxDistance)
            {
                var f=Active;
                if(f==null)return true;
                f.MakeRoom(___spawnPuffMaxDistance);
                return false;
            }
        }

        [HarmonyPatch(typeof(SpawnObject),"generateObject",typeof(Vector2),typeof(Item),typeof(bool))]
        static class Spawned
        {
            static void Prefix(SpawnObject __instance,out int __state)=>__state=__instance.spawnedTileItems.Count;
            static void Postfix(SpawnObject __instance,Vector2 position,Item item,bool save,GameObject __result,int __state)
            {
                var f=Active;
                if(f==null || f.placing || save || f.spawner!=__instance || item.itemName=="Tree")return;
                f.Share(item,position,__result,__state);
            }
        }

        [HarmonyPatch(typeof(global::Object),"Pickup")]
        static class PickedUp
        {
            static bool Prefix(global::Object __instance)
            {
                var f=Active;
                if(f==null || __instance.preventFromTaking)return true;
                return f.Take(f.lying.FirstOrDefault(x=>x.Value.go==__instance.gameObject).Key);
            }
        }

        [HarmonyPatch(typeof(SpawnObject),"PickupTile")]
        static class PickedTile
        {
            static bool Prefix(SpawnObject __instance,Vector3Int pos)
            {
                var f=Active;
                if(f==null || !__instance.pickupsGoToInventory)return true;
                return f.Take(f.lying.FirstOrDefault(x=>!x.Value.go && x.Value.cell==pos).Key);
            }
        }
    }
}
