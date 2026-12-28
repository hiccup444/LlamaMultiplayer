using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    static partial class Street
    {
        static StreetSeasons seasons;

        sealed class StreetSeasons
        {
            // Birch, pine and the small tree in town, spring through winter.
            readonly Sprite[][] leaves={
                new[]{Art("TreeHouse-4.png (2)_1"),Art("TreeHouse-4.png (2)_1"),Art("TreeHouse-4.png (2)_0"),Art("Christmas-3.png_0")},
                new[]{Art("TreeHouse-7.png (2)_1"),Art("TreeHouse-7.png (2)_2"),Art("TreeHouse-8.png_1"),Art("TreeHouse-7.png (2)_0")},
                new[]{Art("Tree (11)_0"),Art("Tree (11)_1"),Art("Tree (11)_2"),Art("Tree (11)_4")}
            };
            readonly List<(SpriteRenderer tree,Sprite[] art)> trees=new List<(SpriteRenderer,Sprite[])>();
            readonly List<SpriteRenderer> lights=new List<SpriteRenderer>();
            readonly GameObject winter=Part("Winter decor",Vector2.zero);
            readonly Material wind;
            internal GameObject tufts;
            int last=-1;

            internal StreetSeasons()
            {
                // Park trees change through the shared leaf shader.
                foreach(var material in Resources.FindObjectsOfTypeAll<Material>())
                    if(material.name=="TreeWindMaterial"){wind=material;break;}
                var date=SceneLookup.One<DateController>();
                if(date && date.winter!=null)
                    foreach(var set in date.winter)
                        if(set)
                            foreach(var r in set.GetComponentsInChildren<SpriteRenderer>(true))
                                if(r.sprite && r.sprite.name=="Winter_15" && r.sortingOrder==1)lights.Add(r);
                Snowman("Winter_1",710,1190);
                Snowman("Winter_0",728,1192);
                Snowman("Winter_2",1426,349);
            }

            void Snowman(string name,int x,int y)
            {
                var go=Put(Art(name),Point(x,y));
                if(go)go.transform.SetParent(winter.transform,true);
            }

            internal void Eaves(SpriteRenderer original,Transform house)
            {
                // These are separate from the houses in town. Follow the eaves when a house changes scale.
                foreach(var light in lights)
                {
                    var at=original.transform.InverseTransformPoint(light.transform.position);
                    if(!original.sprite.bounds.Contains((Vector2)at))continue;
                    var go=Part("Lights",house.TransformPoint(at));
                    go.transform.SetParent(winter.transform,true);
                    var scale=light.transform.lossyScale;
                    var size=original.transform.lossyScale;
                    go.transform.localScale=new Vector3(scale.x/size.x,scale.y/size.y,1);
                    var r=go.AddComponent<SpriteRenderer>();
                    r.sprite=light.sprite;
                    r.sortingOrder=light.sortingOrder;
                    r.sharedMaterial=light.sharedMaterial;
                }
            }

            internal void Tree(int kind,Vector2 foot)
            {
                var art=leaves[kind];
                var go=Put(art[0]??Art("TreeHouse-6.png (1)"),foot);
                if(go)trees.Add((go.GetComponent<SpriteRenderer>(),art));
            }

            internal void ParkTree(string name,Vector2 foot)
            {
                var tree=Put(Art(name)??Art("TreeHouse-6.png (1)"),foot);
                if(!tree)return;
                if(wind)tree.GetComponent<SpriteRenderer>().sharedMaterial=wind;
                tree.AddComponent<FadeWhenPlayerBehind>();
                var shadow=tree.AddComponent<FunkyCode.DayLightCollider2D>();
                shadow.shadowType=FunkyCode.DayLightCollider2D.ShadowType.SpriteProjection;
                shadow.shadowTranslucency=.5f;
            }

            internal void Change(int season)
            {
                if(last==season || season<0 || season>3)return;
                last=season;
                winter.SetActive(season==3);
                tufts.SetActive(season!=3);
                foreach(var (tree,art) in trees)
                    if(art[season])tree.sprite=art[season];
            }
        }
    }
}
