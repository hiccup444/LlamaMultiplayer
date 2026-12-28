using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed class Loot
    {
        public string id,area,item,owner;
        public float x,y;
        public int quantity;
        public string[] instances;
        internal Loot Freeze() => (Loot)MemberwiseClone();
        [Newtonsoft.Json.JsonIgnore] internal float landed;
    }

    internal sealed class Backpack
    {
        readonly JObject root;
        readonly JArray keys,values;
        internal Backpack(string json)
        {
            root=JObject.Parse(json);
            keys=(JArray)root["itemString"]["keys"];
            values=(JArray)root["itemString"]["values"];
            if(keys.Count!=values.Count || keys.Count>1024) throw new FormatException("Invalid inventory");
        }

        int Index(string id)
        {
            for(int i=0;i<keys.Count;i++) if((string)keys[i]==id)return i;
            return -1;
        }

        internal IEnumerable<string> Newest() => keys.Values<string>().Reverse().ToArray();
        internal string LastPiece(string id) => values[Index(id)]["individualId"].Values<string>().LastOrDefault()??"";

        public override string ToString()
        {
            // Unity object ids don't carry over to the other game.
            root["items"]=new JObject { ["keys"]=new JArray(), ["values"]=new JArray() };
            root["currentItem"]=new JObject { ["instanceID"]=0 };
            string selected=(string)root["currentItemId"];
            int held=Index(selected);
            if(held<0 || (string)root["currentitemInstanceId"]!="" &&
                !values[held]["individualId"].Values<string>().Contains((string)root["currentitemInstanceId"]))
            {
                root["currentItemId"]="";
                root["currentitemInstanceId"]="";
            }
            return Native.Compact(root);
        }

        internal bool Take(Loot item,string instance,bool furniture)
        {
            int index=Index(item.item);
            if(index<0 || item.quantity<1 || item.quantity>9999) return false;
            var row=values[index];
            int left=(int)row["count"]-item.quantity;
            if(left<0) return false;
            var list=(JArray)row["individualId"];
            if(furniture)
            {
                if(item.quantity!=1 || string.IsNullOrEmpty(instance) || !list.Values<string>().Contains(instance)) return false;
                list.First(id=>(string)id==instance).Remove();
                item.instances=new[]{instance};
            }
            if(left==0) {keys.RemoveAt(index);values.RemoveAt(index);}
            else row["count"]=left;
            return true;
        }

        internal bool Fits(Native native)
        {
            int used=0;
            var state=(ItemState)native.game.objects[Native.items];
            for(int i=0;i<keys.Count;i++)
            {
                var item=native.Bag.itemDictionaryx.TryGet((string)keys[i]);
                if(!item || (int)values[i]["count"]<=0)return false;
                var ids=(JArray)values[i]["individualId"];
                if(item is FurnitureItem && ids.Count!=0)
                    used+=ids.Values<string>().Select(id=>Inventory.ColourKey(state,item,id)).Distinct().Count();
                else used++;
            }
            return used<=(int)root["maxInventorySize"];
        }

        internal bool Add(Loot item)
        {
            int index=Index(item.item);
            if(index<0)
            {
                if(keys.Count>=(int)root["maxInventorySize"]) return false;
                index=keys.Count;
                keys.Add(item.item);
                values.Add(new JObject {["count"]=0, ["individualId"]=new JArray()});
            }
            var row=values[index];
            row["count"]=(int)row["count"]+item.quantity;
            var ids=(JArray)row["individualId"];
            if(item.instances!=null) foreach(string id in item.instances) ids.Add(id);
            else if(ids.Count==0) ids.Add("");
            return true;
        }
    }

    internal sealed class WorldItems
    {
        readonly Dictionary<string,GameObject> sprites=new Dictionary<string,GameObject>();
        readonly Dictionary<string,int> counts=new Dictionary<string,int>();
        readonly List<string> stale=new List<string>();
        const float drawRange=1024,keepRange=1600; // squared
        readonly Dictionary<string,float> seen=new Dictionary<string,float>();
        internal Dictionary<string,Loot> visible=new Dictionary<string,Loot>();

        internal float retry;
        internal static bool Allowed(Item item)
        {
            if(!item || item is ClothingItem || item is BuildingItem || item is BedItem && item.name=="StartingBed") return false;
            switch(item.itemCategory)
            {
                case ItemCategory.Award: case ItemCategory.Building: case ItemCategory.Generic:
                case ItemCategory.InventoryBoost: return false;
            }
            return !item.date && !item.divorce && !item.marriage;
        }

        internal static Vector2? Landing(PlayerMovement hero)
        {
            Vector2 start=hero.transform.position;
            Vector2 face=hero.direction==Direction.Up ? Vector2.up : hero.direction==Direction.Right ?
                Vector2.right : hero.direction==Direction.Left ? Vector2.left : Vector2.down;
            for(int i=0;i<4;i++)
            {
                var end=start+face*0.85f;
                if (!Physics2D.LinecastAll(start,end).Any(hit=>!hit.collider.isTrigger && !hit.transform.IsChildOf(hero.transform))
                    && !Physics2D.OverlapCircleAll(end,0.16f).Any(c=>!c.isTrigger && !c.transform.IsChildOf(hero.transform)))
                    return end;
                face=new Vector2(-face.y,face.x);
            }
            return null;
        }

        internal void Clear()
        {
            foreach(var sprite in sprites.Values) if(sprite) UnityEngine.Object.Destroy(sprite);
            sprites.Clear();
            counts.Clear();
            seen.Clear();
        }

        internal void Draw(Session s,PlayerMovement hero)
        {
            float now=Time.unscaledTime;
            Vector2 here=hero.transform.position;
            foreach(var pair in sprites)
                if(!pair.Value || !visible.TryGetValue(pair.Key,out var l) || l.area!=s.area || l.quantity!=counts[pair.Key] ||
                    (new Vector2(l.x,l.y)-here).sqrMagnitude>keepRange)stale.Add(pair.Key);
            // A pile that grew lands again, and the host makes its owner wait again too.
            foreach(string id in stale)
            {
                if(sprites[id])UnityEngine.Object.Destroy(sprites[id]);
                sprites.Remove(id);
                counts.Remove(id);
                seen.Remove(id);
            }
            stale.Clear();
            foreach(var drop in visible.Values)
            {
                if(drop.area!=s.area) continue;
                Vector2 target=new Vector2(drop.x,drop.y);
                float distance=(here-target).sqrMagnitude;
                if(distance>drawRange) continue;
                if(!sprites.TryGetValue(drop.id,out var go))
                {
                    var item=hero.playerInventory.itemDictionaryx.TryGet(drop.item);
                    if(!item || !item.ItemSprite) continue;
                    go=sprites[drop.id]=new GameObject("Dropped "+item.Id);
                    seen[drop.id]=now;
                    counts[drop.id]=drop.quantity;
                    var sprite=go.AddComponent<SpriteRenderer>();
                    sprite.sprite=item.ItemSprite;
                    sprite.sortingOrder=12;
                    float width=Mathf.Max(sprite.sprite.bounds.size.x,sprite.sprite.bounds.size.y);
                    go.transform.localScale=Vector3.one*(0.5f/Mathf.Max(.01f,width));
                    if(drop.quantity>1) new Nameplate(go.transform,drop.quantity.ToString(),.4f);
                }
                float age=now-seen[drop.id];
                if(age<.45f) target.y+=.35f*Mathf.Abs(Mathf.Sin(age*14f))*(1-age/.45f);
                go.transform.position=target;
                if(distance>.33f || age<.45f || s.pending || now<retry) continue;
                if(drop.owner==s.Me && age<1.6f) continue;
                var type=hero.playerInventory.itemDictionaryx.TryGet(drop.item);
                if(!type || !hero.playerInventory.HasRoomFor((ItemState)s.native.game.objects[Native.items],type,drop.instances?[0]??"")) continue;
                if(!s.BagReady())return;
                retry=now+.6f;
                s.Action(new Parcel{op="pickup",key=drop.id});
                break;
            }
        }
    }
}
