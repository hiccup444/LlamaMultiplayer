using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    sealed partial class GreenMap
    {
        static GreenMap showing;
        const string district="Areas/Green/";

        void Guide(int slot)
        {
            if(GameSaveManager.SelectedAccountId!=Native.slot)return;
            string id=district+slot;
            if(MapPinArrow.IsPinned(id))
            {
                MapPinArrow.ClearPin();
                map.ShowPinFeedback(Loc.Get("ui.map_pin_removed"));
            }
            else
            {
                string label=Language.Say(Homes.Title(slot));
                MapPinArrow.SetPin(id,Street.Door(slot),null,label);
                map.ShowPinFeedback(Loc.Format("ui.map_pin_set",label));
            }
            map.RefreshPins();
            Refresh();
        }

        [HarmonyPatch(typeof(Session),"Dispose")]
        static class Forget
        {
            static void Prefix()
            {
                // Close the map while it can still unsubscribe from the player's controls.
                if(showing && showing.map && showing.map.isActiveAndEnabled)showing.map.gameObject.SetActive(false);
                Street.ForgetMap();
                if(GameSaveManager.SelectedAccountId!=Native.slot)return;
                for(int i=1;i<=Homes.Count;i++)
                    if(MapPinArrow.IsPinned(district+i)){MapPinArrow.ClearPin();break;}
            }
        }

        static bool Outside(out Vector2 here)
        {
            var s=Plugin.Current;
            here=default;
            if(s?.homes==null || s.area!="MainScene" || !s.hero)return false;
            here=s.hero.transform.position;
            return true;
        }

        static bool Turn(Vector2 at)=>at==Street.FarmEntry || at==Street.WaterEntry ||
            at==Street.FarmTurn || at==Street.WaterTurn;

        // Reopening the map normally zooms in on a pinned portrait. It's on the other page.
        [HarmonyPatch(typeof(MapController),"RefreshCharacterGroups")]
        static class Portrait
        {
            static void Postfix(MapController __instance,ref MapPinClick ___pinnedPin,ref bool ___frameTickedOnOpen,ref bool ___frameRouteWhenReady)
            {
                if(!showing || showing.map!=__instance || !showing.Open)return;
                ___pinnedPin=null;
                ___frameTickedOnOpen=false;
                ___frameRouteWhenReady=false;
            }
        }

        [HarmonyPatch(typeof(MapController),"FramePinnedRoute")]
        static class Zoom
        {
            static bool Prefix(MapController __instance)=>!showing || showing.map!=__instance || !showing.Open;
        }

        [HarmonyPatch(typeof(MapController),"FocusPlayer")]
        static class Focus
        {
            static bool Prefix(MapController __instance)
            {
                if(!showing || showing.map!=__instance || !showing.Open)return true;
                if(showing.you && showing.you.gameObject.activeSelf)__instance.dragController.SnapTo(showing.you);
                return false;
            }
        }

        [HarmonyPatch(typeof(MapPinArrow),"SnapToDoor")]
        static class Door
        {
            static void Postfix(ref Vector2 __result)
            {
                if(Outside(out var here))__result=Street.Waypoint(here,__result);
            }
        }

        // The cached town graph can't draw a route from a cottage. Start the trail once outside.
        [HarmonyPatch(typeof(MapPinArrow),"CopyIndoorMapRoute")]
        static class Indoors
        {
            static bool Prefix()=>Homes.Parse(Plugin.Current?.area)<1;
        }

        [HarmonyPatch(typeof(MapPinArrow),"SnapIndoorTarget")]
        static class Entrance
        {
            static void Postfix(Vector2 start,ref Vector2 __result)
            {
                if(Plugin.Current?.homes!=null)__result=Street.Waypoint(start,__result);
            }
        }

        // They can be walking in the other half of MainScene or already in the house.
        [HarmonyPatch(typeof(MapPinArrow),"TryTrackedCharacter")]
        static class Walking
        {
            static void Postfix(Vector2 position,ref bool __result)
            {
                if(__result && Outside(out var here) && Street.Contains(here)!=Street.Contains(position))__result=false;
            }
        }

        [HarmonyPatch(typeof(MapPinArrow),"TryCharacterWhereabouts")]
        static class Visiting
        {
            static void Postfix(bool __result,ref Vector2 target,ref string scene)
            {
                if(!__result || !Outside(out var here))return;
                int slot=Homes.Parse(scene);
                if(slot>0)target=Street.Door(slot);
                target=Street.Waypoint(here,target);
                // SnapToDoor may already have picked the turn on our side of town.
                if(Turn(target))scene=null;
            }
        }

        // Passing through the sign isn't the end of the walk.
        [HarmonyPatch(typeof(MapPinArrow),"RouteArrives")]
        static class Arrive
        {
            static void Postfix(Vector2 target,ref bool __result)
            {
                if(Plugin.Current?.homes!=null && Turn(target))__result=false;
            }
        }

        // Let the street seeker choose its graph. The town graph ends before this street.
        [HarmonyPatch(typeof(MapPinArrow),"RequestPath")]
        static class Plan
        {
            static void Prefix(Vector2 start,Vector2 ___lastPathTarget,ref bool ___inMainScene,
                ref bool ___hasPath,ref float ___nextRepathTime,out bool __state)
            {
                __state=___inMainScene;
                if(!__state || Plugin.Current?.homes==null)return;
                bool green=Street.Contains(start);
                if(green!=Street.Contains(___lastPathTarget))
                {
                    ___hasPath=false;
                    ___nextRepathTime=0;
                }
                if(green)___inMainScene=false;
            }

            static void Finalizer(bool __state,ref bool ___inMainScene)=>___inMainScene=__state;
        }

        [HarmonyPatch(typeof(MapPinArrow),"CopyMapRoute")]
        static class Line
        {
            static void Postfix(List<Vector2> points,ref bool __result)
            {
                if(!__result || points.Count<2 || !showing)return;
                bool green=Street.Contains(MapPinArrow.MapToWorld(points[0]));
                if(green!=showing.Open || green!=Street.Contains(MapPinArrow.MapToWorld(points[points.Count-1])))
                {
                    points.Clear();
                    __result=false;
                    return;
                }
                if(!green)return;
                for(int i=0;i<points.Count;i++)
                    points[i]=Street.OnMap(MapPinArrow.MapToWorld(points[i]));
            }
        }

        [HarmonyPatch(typeof(MapController),"UpdateRoute")]
        static class Dots
        {
            static void Postfix(MapController __instance,List<RectTransform> ___routeDots)
            {
                if(!showing || showing.map!=__instance || ___routeDots.Count==0)return;
                var layer=showing.Open?showing.page:showing.town;
                if(___routeDots[0].parent==layer && ___routeDots[___routeDots.Count-1].parent==layer)return;
                foreach(var dot in ___routeDots)
                    if(dot.parent!=layer)
                    {
                        dot.SetParent(layer,false);
                        dot.SetAsFirstSibling();
                    }
            }
        }
    }
}
