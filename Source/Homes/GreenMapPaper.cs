using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    static partial class Street
    {
        // Same walks as the street. South is the bottom of both maps.
        internal static Vector2 OnMap(Vector2 world)=>Vector2.Scale(world-bounds.center,new Vector2(4.8f,3.85f));

        internal static Sprite Gate()
        {
            string[] roof={"      w      ","     wgw     ","    wglgw    ","   wglllgw   ","  wglllllgw  ",
                " wglllllllgw ","wgggggggggggw"," wwlllllllww ","  wwwrrrwww  ","  wwwrbrwww  ",
                "  wwwrbrwww  ","  wrrrrrrrw  ","   wwwwwww   "};
            var image=new Texture2D(13,13,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
            for(int y=0;y<13;y++)for(int x=0;x<13;x++)
                image.SetPixel(x,12-y,roof[y][x] switch
                {
                    'w'=>Color.white,'g'=>new Color32(20,116,83,255),'l'=>new Color32(112,226,148,255),
                    'r'=>new Color32(155,81,71,255),'b'=>new Color32(255,222,135,255),_=>Color.clear
                });
            image.Apply(false,true);
            return Sprite.Create(image,new Rect(0,0,13,13),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        }

        // The first time you open the map might be inside a cottage, after town unloads.
        static readonly Sprite[] mapArt=new Sprite[Homes.Count];
        internal static void ForgetMap()=>System.Array.Clear(mapArt,0,mapArt.Length);

        internal static void MapHouses(RectTransform paper,Sprite gate,System.Action<RectTransform,int> link)
        {
            for(int i=0;i<steps.Length;i++)
            {
                var sprite=mapArt[i];
                var foot=Point(steps[i].x+(sprite?widths[i]*.5f-offsets[i]:0),steps[i].y);
                var image=new GameObject("Cottage "+(i+1),typeof(RectTransform)).AddComponent<Image>();
                image.sprite=sprite?sprite:gate;
                var rect=image.rectTransform;
                rect.SetParent(paper,false);
                rect.sizeDelta=sprite?sprite.rect.size*.185f:Vector2.one*24;
                rect.pivot=new Vector2(.5f,0);
                rect.anchoredPosition=OnMap(foot);
                link(rect,i+1);
            }
        }

        internal static Texture2D DrawMap()
        {
            const int w=464,h=304;
            var pixels=new Color32[w*h];
            var grass=new Color32(182,242,153,255);
            var road=new Color32(255,221,170,255);
            var rim=new Color32(239,188,137,255);
            var shade=new Color32(83,175,120,255);
            var edge=new Color32(53,147,112,255);
            var green=new Color32(101,217,127,255);
            var light=new Color32(161,238,115,255);
            var white=new Color32(255,251,225,255);
            var pink=new Color32(250,152,171,255);
            var wood=new Color32(162,94,81,255);
            var rng=new System.Random(346);
            void Box(int x,int y,int width,int height,Color32 tint)
            {
                int left=Mathf.Max(0,x),right=Mathf.Min(w,x+width);
                for(int j=Mathf.Max(0,y);j<Mathf.Min(h,y+height);j++)
                    for(int i=left;i<right;i++)pixels[j*w+i]=tint;
            }
            void Bush(int x,int y,bool flowers=false)
            {
                Box(x-6,y-3,12,6,edge);
                Box(x-4,y-5,8,10,edge);
                Box(x-5,y-2,10,6,green);
                Box(x-3,y+2,6,3,light);
                Box(x-4,y,3,2,light);
                if(!flowers)return;
                Box(x-3,y+1,3,2,white);
                Box(x+1,y-1,3,3,pink);
                Box(x+2,y+3,2,2,pink);
            }
            void Bench(int x,int y)
            {
                Box(x-8,y-3,16,6,wood);
                Box(x-7,y-1,14,1,road);
                Box(x-7,y+2,14,1,pink);
            }

            var paths=new bool[96*78];
            for(int i=0;i<paths.Length;i++)paths[i]=OnRoad(i%96*16+8,1240-i/96*16);
            for(int y=0;y<h;y++)
                for(int x=0;x<w;x++)
                {
                    int col=(int)((x-w/2)/4.8f+48),row=(int)((y-h/2)/3.85f+39);
                    bool path=paths[Mathf.Clamp(row,0,77)*96+Mathf.Clamp(col,0,95)];
                    bool border=col<5 || col>90 || row<4 || row>71;
                    pixels[y*w+x]=path?road:border?shade:grass;
                }
            for(int y=1;y<h-1;y++)
                for(int x=1;x<w-1;x++)
                {
                    int i=y*w+x;
                    if(pixels[i].r==road.r && (pixels[i-w].r<road.r && pixels[i-w].r!=rim.r ||
                        pixels[i-1].r<road.r && pixels[i-1].r!=rim.r))pixels[i]=rim;
                }
            for(int i=0;i<440;i++)
            {
                int x=rng.Next(2,w-2),y=rng.Next(2,h-2);
                if(pixels[y*w+x].r!=grass.r)continue;
                Box(x,y,2,1,i%7==0?white:light);
            }
            for(int x=0;x<w;x+=7)
            {
                Bush(x,282+rng.Next(6));
                if(Mathf.Abs(x-232)>18)Bush(x,12+rng.Next(6));
            }
            for(int y=0;y<h;y+=7)
            {
                Bush(19+rng.Next(7),y);
                if(Mathf.Abs(y-210)>14)Bush(439+rng.Next(7),y);
            }
            foreach(int x in new[]{93,371})
            {
                Box(x-2,170,4,8,wood);
                Bush(x-5,181);Bush(x+5,181);Bush(x,187);
                Bush(x-14,170,true);Bush(x+14,170,true);
                Bench(x-22,155);Bench(x+22,155);
            }
            foreach(int x in new[]{170,294})
            {
                Bench(x,180);
                Bush(x-13,182,true);Bush(x+13,182,true);
            }
            foreach(var foot in steps)
            {
                var at=OnMap(Point(foot.x,foot.y));
                int x=232+Mathf.RoundToInt(at.x),y=152+Mathf.RoundToInt(at.y);
                Bush(x-25,y,true);Bush(x+25,y,true);
            }

            // Gazebo on the middle walk.
            Box(217,175,30,2,white);
            Box(219,177,3,13,white);Box(242,177,3,13,white);
            for(int i=0;i<12;i++)
                Box(215+i,190+i,34-i*2,1,i%3==0?white:new Color32(160,147,199,255));
            Box(229,202,6,3,white);
            var map=new Texture2D(w,h,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            map.SetPixels32(pixels);
            map.Apply(false,true);
            return map;
        }
    }
}
