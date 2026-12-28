using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random=System.Random;

namespace LlamaCoop
{
    static partial class Street
    {
        static readonly string[] houses={
            "Neighborhood clone-1.png (1)_0","Neighborhood clone-1.png (1)_1",
            "Neighborhood clone-1.png (1)_5","Neighborhood clone-1.png (1)_4",
            "Neighborhood clone-1.png (1)_2","Neighborhood clone-1.png (1) 1_3","Violet cottage_0"
        };
        static readonly int[] offsets={100,106,112,45,117,121,75},widths={166,213,224,168,155,241,156};
        static readonly int[] thresholds={36,25,34,55,32,32,13},openings={70,62,59,46,37,39,40};
        static readonly List<UnityEngine.Object> made=new List<UnityEngine.Object>();
        static readonly Dictionary<string,Sprite> sprites=new Dictionary<string,Sprite>();
        static Material lit;

        static Sprite Art(string name)=>sprites.TryGetValue(name,out var image)?image:null;

        // The gazebo and lamp are parts of larger sheets.
        static Sprite Cut(Texture2D texture,int x,int y,int w,int h)
        {
            if(!texture || texture.width<x+w || texture.height<y+h)return null;
            var sprite=Sprite.Create(texture,new Rect(x,y,w,h),new Vector2(.5f,.5f),16,0,SpriteMeshType.FullRect);
            made.Add(sprite);
            return sprite;
        }

        static GameObject Part(string name,Vector2 at)
        {
            var piece=new GameObject(name);
            piece.transform.SetParent(root.transform,false);
            piece.transform.position=at;
            return piece;
        }

        static void Block(Vector2 at,float width,float height)
        {
            var go=Part("Footprint",at);
            go.layer=13;
            go.AddComponent<BoxCollider2D>().size=new Vector2(width,height);
        }

        // Keep the feet on the same line across sprite pivots.
        static GameObject Put(Sprite sprite,Vector2 foot)
        {
            if(!sprite)return null;
            var go=Part(sprite.name,foot);
            go.transform.position=foot-new Vector2(sprite.bounds.center.x,sprite.bounds.min.y);
            var r=go.AddComponent<SpriteRenderer>();
            r.sprite=sprite;
            r.spriteSortPoint=SpriteSortPoint.Pivot;
            if(lit)r.sharedMaterial=lit;
            return go;
        }

        // Keep the house's outline. We supply the door.
        static void Facade(int i,Vector2 foot)
        {
            var go=Put(Art(houses[i]),foot);
            if(!go)return;
            go.layer=13;
            go.SetActive(false);
            go.AddComponent<FadeWhenPlayerBehind>();
            var renderer=go.GetComponent<SpriteRenderer>();
            mapArt[i]=renderer.sprite;
            foreach(var source in FunkyCode.DayLightCollider2D.List)
            {
                if(!source || !source.TryGetComponent<SpriteRenderer>(out var r) || r.sprite!=renderer.sprite)continue;
                renderer.sharedMaterial=r.sharedMaterial;
                seasons.Eaves(r,go.transform);
                foreach(var box in r.GetComponents<BoxCollider2D>())
                {
                    if(box.isTrigger || !box.enabled)continue;
                    var wall=go.AddComponent<BoxCollider2D>();
                    wall.offset=box.offset;
                    wall.size=box.size;
                }
                foreach(var polygon in r.GetComponents<PolygonCollider2D>())
                {
                    if(polygon.isTrigger || !polygon.enabled)continue;
                    var wall=go.AddComponent<PolygonCollider2D>();
                    wall.offset=polygon.offset;
                    wall.pathCount=polygon.pathCount;
                    for(int j=0;j<polygon.pathCount;j++)wall.SetPath(j,polygon.GetPath(j));
                }
                break;
            }
            if(!go.GetComponent<Collider2D>())
            {
                var wall=go.AddComponent<BoxCollider2D>();
                wall.size=new Vector2((widths[i]-8)/16f,5);
                wall.offset=foot-(Vector2)go.transform.position+Vector2.up*2.5f;
            }
            var shadow=go.AddComponent<FunkyCode.DayLightCollider2D>();
            shadow.shadowType=FunkyCode.DayLightCollider2D.ShadowType.Collider2D;
            shadow.shadowTranslucency=.5f;
            go.SetActive(true);
        }

        static InteractableEntity Action(Vector2 at,string name,System.Action run,InteractionUtil.PromptTextType type)
        {
            var go=Part(name,at);
            var trigger=go.AddComponent<BoxCollider2D>();
            trigger.isTrigger=true;
            trigger.size=new Vector2(1.6f,1f);
            var entity=go.AddComponent<InteractableEntity>();
            entity.inputAction=Session.Controls().GetInputAction("Interact");
            entity.targetNameOverride=Language.Say(name);
            entity.promptTextType=type;
            entity.RegisterOnInteractCallback(run);
            return entity;
        }

        static void Sign(Session s,Vector2 at,string name,Vector2 to)
        {
            Put(Art("New Piskel (7)-1.png_3")??Art("Lamp-1.png (1)_1"),at);
            signs.Add(Action(at,name,()=>Cross(s,to),InteractionUtil.PromptTextType.Travel));
        }

        static void Build(Session s)
        {
            var rng=new Random(346);
            var shader=Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if(shader)
            {
                lit=new Material(shader);
                made.Add(lit);
            }
            foreach(var image in Resources.FindObjectsOfTypeAll<Sprite>())sprites[image.name]=image;
            seasons=new StreetSeasons();
            Texture2D grass=null,lamp=null,park=null;
            foreach(var t in Resources.FindObjectsOfTypeAll<Texture2D>())
                switch(t.name)
                {
                    case "Grass and Sidewalk":grass=t;break;
                    case "Lamp":lamp=t;break;
                    case "Flower shop & Park-1.png (4)":park=t;break;
                }
            Pave(grass,rng);
            var light=Cut(lamp,8,5,17,49)??Art("Lamp-1.png (1)_1");
            void Bush(float x,float y)=>Put(Art("Bush 1_"+rng.Next(4)),Point(x,y));
            void Tree(float x,float y)=>seasons.Tree(rng.Next(3),Point(x,y));

            // Leave the paths open to the two signs.
            for(int x=0;x<1560;x+=42)
            {
                Tree(x,100+rng.Next(-9,9));
                if(Mathf.Abs(x-768)>80)
                {
                    Tree(x,1236+rng.Next(-10,10));
                    Tree(x+20,1284);
                }
            }
            for(int y=100;y<1250;y+=41)
            {
                Tree(66+rng.Next(-10,9),y);
                Tree(18,y+16);
                if(Mathf.Abs(y-384)<70)continue;
                Tree(1476+rng.Next(-8,9),y);
                Tree(1520,y+16);
            }
            Block(Point(768,36),96,5);
            Block(Point(28,624),4,78);
            Block(Point(1508,166),4,21);
            Block(Point(1508,837),4,51);
            Block(Point(364,1226),46,4);
            Block(Point(1172,1226),46,4);
            Block(Point(768,1246),6,1);
            Block(Point(1532,384),1,8);
            for(int i=0;i<steps.Length;i++)
            {
                int slot=i+1;
                var p=steps[i];
                float x=p.x-offsets[i]+widths[i]*.5f;
                Facade(i,Point(x,p.y));
                Bush(x-widths[i]*.5f,p.y+4);
                Bush(x+widths[i]*.5f,p.y+4);
                Put(Art("Prairie flowers (1)_4"),Point(p.x-32,p.y+5));
                Put(light,Point(p.x-46,p.y+45));
                // The original walls leave a gap for the transition to the NPC's house.
                Block(Point(p.x,p.y-thresholds[i]),openings[i]/16f,.25f);
                float depth=1+thresholds[i]/16f;
                var door=Action(Door(slot)+Vector2.up*.6f,Homes.Sign(slot),()=>Homes.Enter(slot),InteractionUtil.PromptTextType.Enter);
                var porch=door.GetComponent<BoxCollider2D>();
                porch.size=new Vector2(1.8f,depth);
                porch.offset=Vector2.up*(depth*.5f-.5f);
                doors[i]=door;
                SpousePaths.Door(slot,root.transform);
            }
            var bench=Art("forest-3.png_9");
            void Bench(int x,int y)
            {
                if(Put(bench,Point(x,y)))Block(Point(x,y-18),3.7f,.7f);
            }
            foreach(int x in new[]{304,1232})
            {
                seasons.ParkTree("Fair trees and balloons_0",Point(x,565));
                Block(Point(x,548),2,1);
                foreach(int side in new[]{-1,1})
                {
                    Bush(x+side*60,568);
                    Bench(x+side*76,614);
                    Bush(x+side*114,610);
                }
            }
            foreach(int x in new[]{560,976})
            {
                Bench(x,519);
                Bush(x-42,500);
                Bush(x+42,500);
            }
            foreach(int x in new[]{644,892})
            {
                seasons.ParkTree("TreeHouse-6.png (1)",Point(x,505));
                Block(Point(x,492),2,1.25f);
                for(int dx=-32;dx<=32;dx+=32)Bush(x+dx,512);
            }
            var gazebo=Put(Cut(park,175,176,100,146),Point(768,533));
            if(gazebo)
            {
                gazebo.AddComponent<FadeWhenPlayerBehind>();
                Block(Point(728,512),.5f,.75f);
                Block(Point(808,512),.5f,.75f);
            }
            foreach(int x in new[]{692,844})Put(light,Point(x,534));
            foreach(int x in new[]{194,426,1110,1342})
                foreach(int y in new[]{438,1054})Put(light,Point(x,y));
            foreach(int x in new[]{480,1056})
                foreach(int dx in new[]{-50,50})Bush(x+dx,1153);
            foreach(int x in new[]{690,846})Put(light,Point(x,1156));
            Sign(s,farmSign,"The Green",FarmEntry);
            Sign(s,waterSign,"The Green",WaterEntry);
            Sign(s,Point(807,1180),"Farmhouse",FarmTurn);
            Sign(s,Point(1470,347),"Waterfront",WaterTurn);
            sprites.Clear();
        }

        static Tile Patch(Sprite sprite,Color tint)
        {
            var tile=ScriptableObject.CreateInstance<Tile>();
            tile.colliderType=Tile.ColliderType.None;
            tile.sprite=sprite;
            tile.color=tint;
            made.Add(tile);
            return tile;
        }

        static Tilemap Layer(string name,Transform parent)
        {
            var go=Part(name,bounds.min);
            go.transform.SetParent(parent,true);
            var map=go.AddComponent<Tilemap>();
            var draw=go.AddComponent<TilemapRenderer>();
            draw.sortingLayerName="Background";
            draw.sortingOrder=name=="Lawn"?0:1;
            if(lit)draw.sharedMaterial=lit;
            foreach(var ground in SeasonChanging.active)
                if(ground && ground.grass && ground.TryGetComponent<TilemapRenderer>(out var source))
                {
                    draw.sharedMaterial=source.sharedMaterial;
                    break;
                }
            return map;
        }

        // Two batched layers instead of a GameObject for every square.
        static void Pave(Texture2D grass,Random rng)
        {
            var baseMap=Part("Ground",bounds.min).AddComponent<Grid>();
            var lawn=Layer("Lawn",baseMap.transform);
            var detail=Layer("Grass",baseMap.transform);
            seasons.tufts=detail.gameObject;
            var size=new BoundsInt(0,0,0,96,78,1);
            var ground=new TileBase[96*78];
            var blades=new TileBase[ground.Length];
            var green=new Tile[4];
            var accents=new Tile[6];
            for(int i=0;i<green.Length;i++)
                green[i]=Patch(Cut(grass,64+i%2*16,160+i/2*16,16,16)??Art("Stone-1.png"),Color.white);
            for(int i=0;i<accents.Length;i++)accents[i]=Patch(Art("Thingys to put on grass (3)_"+i),Color.white);
            var stone=Patch(Art("Stone-1.png"),Color.white);
            for(int i=0;i<ground.Length;i++)
            {
                bool path=OnRoad((i%96)*16+8,1240-(i/96)*16);
                ground[i]=path?stone:green[rng.Next(4)];
                if(!path && rng.Next(7)==0)blades[i]=accents[rng.Next(6)];
            }
            lawn.SetTilesBlock(size,ground);
            detail.SetTilesBlock(size,blades);
        }
    }
}
