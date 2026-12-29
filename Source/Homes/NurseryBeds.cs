using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Both firstborns can get the same bed when their parents move in together.
    static partial class NurseryBeds
    {
        const int builtIn=5;
        static readonly Vector2[] beds={
            new Vector2(13.01f,18.10f),new Vector2(16.02f,18.10f),
            new Vector2(19.05f,18.30f),new Vector2(22.04f,18.30f),new Vector2(25.04f,18.30f),
            // The lower row starts past the doorway.
            new Vector2(16.02f,13.30f),new Vector2(19.05f,13.30f),
            new Vector2(22.04f,13.30f),new Vector2(25.04f,13.30f)
        };

        internal static void Assign(List<Youngster> kids)
        {
            var used=new int[Homes.Count+1];
            foreach(var kid in kids)
            {
                int bed=kid.personality;
                if((used[kid.door]&(1<<bed))!=0)
                {
                    bed=0;
                    while((used[kid.door]&(1<<bed))!=0)bed++;
                }
                used[kid.door]|=1<<bed;
                kid.bed=bed;
            }
            for(int door=0;door<used.Length;door++)
                if(used[door]>>builtIn!=0)ExtraBeds(kids,door);
        }

        static void ExtraBeds(List<Youngster> kids,int door)
        {
            int next=builtIn,shared=0;
            var room=Homes.Room(door);
            foreach(var kid in kids)
            {
                if(kid.door!=door || kid.bed<builtIn)continue;
                while(next<beds.Length && Furnished(room,beds[next]))next++;
                if(next<beds.Length)
                {
                    kid.bed=next++;
                    continue;
                }

                // If the whole row is furnished, share rather than cover someone's furniture.
                var sibling=kids.Find(other=>other.door==door && other.bed==shared);
                sibling.bed=beds.Length+shared*2;
                kid.bed=sibling.bed+1;
                shared++;
            }
        }

        static bool Furnished(string room,Vector2 at)
        {
            var n=Plugin.Current.native;
            var space=new Rect(at.x-1.25f,at.y-2,2.5f,4);
            return Blocked(Native.fixtures) || Blocked(Native.decor);

            bool Blocked(int row)
            {
                var furniture=(PlacedItems)n.game.objects[row];
                foreach(var piece in furniture.GetPlacedItems(room))
                {
                    if(space.Contains(piece.itemPosition))return true;
                    var item=n.Bag.itemDictionaryx.TryGet(piece.itemId);
                    var sprite=item?item.DirectionToSprite(piece.direction):null;
                    if(!sprite)continue;
                    var box=sprite.bounds;
                    if(space.Overlaps(new Rect(piece.itemPosition+(Vector2)box.min,box.size)))return true;
                }
                return false;
            }
        }

        static Vector2 Pillow(int slot)
        {
            if(slot<beds.Length)return beds[slot];
            int half=slot-beds.Length;
            return beds[half/2]+Vector2.right*(half%2==0?-.40f:.40f);
        }

        internal static void Move(Youngster kid,ref List<CharacterPath> paths)
        {
            var from=beds[kid.personality];
            var to=Pillow(kid.bed);
            paths=new List<CharacterPath>(paths);
            for(int i=0;i<paths.Count;i++)
            {
                if(paths[i].scene!="PlayerHouse")continue;
                var leg=paths[i]=(CharacterPath)paths[i].Clone();
                if(leg.src && (leg.SrcLocation()-from).sqrMagnitude<.1f)leg.startBeyondSrcBy=to-leg.src.value;
                if(leg.dest && (leg.FinalDest()-from).sqrMagnitude<.1f)leg.goBeyondDestBy=to-leg.dest.value;
            }
        }

        [HarmonyPatch(typeof(CharacterManager),"SetupCharactersInScene")]
        static class Room
        {
            static void Postfix()
            {
                var s=Plugin.Current;
                if(s?.homes==null || !s.running)return;
                int door=Homes.Inside;
                if(door<0 || Homes.Level(door)<2)return;
                // The last nursery bed has a placement trigger and no saved furniture record.
                var original=GameObject.Find("House2/Bed (3)");
                if(!original)return;
                var room=original.transform.parent;
                int used=0;
                foreach(var child in s.visitingKids.list)
                    if(child.door==door)used|=1<<child.bed;
                aisle=new Aisle(used);
                for(int i=builtIn;i<beds.Length;i++)
                {
                    string name="Spare bed "+i;
                    var copy=room.Find(name);
                    bool need=(used&(1<<i))!=0;
                    if(copy)copy.gameObject.SetActive(need);
                    else if(need)
                    {
                        var bed=Object.Instantiate(original,room);
                        bed.name=name;
                        bed.transform.position+=(Vector3)(beds[i]-beds[builtIn-1]);
                    }
                }
            }
        }
    }
}
