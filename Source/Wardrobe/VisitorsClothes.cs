using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LlamaCoop
{
    static class VisitorsClothes
    {
        static Action<PlayerGearSocket> dress;
        static System.Type rig;
        static MethodInfo scan;
        static FieldInfo dirty;
        static ConstructorInfo create;
        static FieldInfo art,mask,slot,piece,sheet,path;

        internal static void Connect()
        {
            dress=WardrobeApi.Call<Action<PlayerGearSocket>>("Plugin","Dress");
            rig=WardrobeApi.Class("OutfitRenderer");
            scan=WardrobeApi.Method("OutfitRenderer","Scan");
            dirty=WardrobeApi.Field("OutfitRenderer","dirty");
            piece=WardrobeApi.Field("Piece","definition");
            slot=WardrobeApi.Field("Piece","slot");
            sheet=WardrobeApi.Field("Piece","sheet");
            path=WardrobeApi.Field("SheetFile","path");
            art=WardrobeApi.Field("Piece","art");
            mask=WardrobeApi.Field("ArtworkLayers","dyeMask");
            create=AccessTools.Constructor(WardrobeApi.Class("Piece"),new[]{
                typeof(string),typeof(int),piece.FieldType,typeof(string),typeof(bool)});
        }

        // A dyed mask paints the sheet itself. Two players in the same shirt can pick different colors.
        static object Separate(string key,object item)
        {
            var layers=art.GetValue(item);
            if(layers==null || mask.GetValue(layers)==null)return item;
            return create.Invoke(new[]{key,slot.GetValue(item),piece.GetValue(item),path.GetValue(sheet.GetValue(item)),false});
        }

        internal static void Dress(List<PlayerGearSocket> gear,string json)
        {
            if(!WardrobeApi.Clothes || gear.Count==0)return;
            var look=Closet.From(json);
            if(look==null)return;
            var keys=look["keys"] as JArray;
            if(keys?.Count!=7 || !(look["dyes"] is JArray dyes) || dyes.Count!=21)return;

            var mine=Closet.outfit.GetValue(null);
            var borrowed=new List<string>();
            var copies=new Dictionary<string,object>();
            try
            {
                var items=new string[4];
                var extra=new string[3];
                for(int i=0;i<7;i++)
                {
                    string key=(string)keys[i];
                    if(key==null || WardrobeApi.pieces[key]==null)continue;
                    var original=WardrobeApi.pieces[key];
                    var copy=Separate(key,original);
                    if(copy!=original)
                    {
                        copies[key]=original;
                        WardrobeApi.pieces[key]=copy;
                    }
                    if(Closet.owned.Add(key))borrowed.Add(key);
                    if(i<4)items[i]=key;
                    else extra[i-4]=key;
                }
                // Wardrobe only asks who owns a piece while fitting the sockets.
                var wearing=JObject.FromObject(new {items,extra,dyes});
                Closet.outfit.SetValue(null,wearing.ToObject(Closet.outfit.FieldType));
                foreach(var part in gear)part.isPlayer=true;
                foreach(var part in gear)dress(part);
                var renderer=gear[0].transform.parent.GetComponent(rig);
                if(renderer)
                {
                    scan.Invoke(renderer,null);
                    dirty.SetValue(renderer,false);
                }
            }
            finally
            {
                foreach(var part in gear)part.isPlayer=false;
                Closet.outfit.SetValue(null,mine);
                foreach(string key in borrowed)Closet.owned.Remove(key);
                foreach(var entry in copies)WardrobeApi.pieces[entry.Key]=entry.Value;
            }
        }
    }
}
