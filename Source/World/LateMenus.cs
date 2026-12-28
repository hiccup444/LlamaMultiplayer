using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace LlamaCoop
{
    // The farm's clock doesn't stop for one person's menu, and the day report can't open over it.
    internal sealed partial class Session
    {
        const float menuWait=30; // seconds, for a chat or a small game that Escape can't close
        const float escapeGap=.3f;
        float menuSince, nextEscape;
        bool reportOwed;

        bool InSmallGame => !Watching && (area=="Mini" || area?.StartsWith("Mini#",StringComparison.Ordinal)==true);

        // Close it the way the player would, so chests and carts put everything back.
        bool ClosingMenus()
        {
            var menu=GameMenu;
            // Escape would quit a small game.
            if(!menu || !menu.open || InSmallGame){menuSince=0;return false;}
            if(menuSince==0){menuSince=Now;nextEscape=0;}
            if(Now-menuSince>menuWait)return false;
            if(Now<nextEscape)return true;
            nextEscape=Now+escapeGap;
            foreach(var close in EscapeKey.listeners.ToArray())
            {
                if(!menu.open)break;
                try {close(default);}
                catch(Exception e) {plugin.Warn("Closing a menu",e);}
            }
            return menu.open;
        }

        // The report pays the day's reputation, so it still has to be worked out when there's no room to show it.
        void PayQuietly()
        {
            var panel=clock && clock.DayUpdater?clock.DayUpdater.GetComponent<DayUpdater>():null;
            if(!panel)return;
            summaryDay=Today;
            // It starts coroutines, so it has to be on for a moment.
            panel.gameObject.SetActive(true);
            try {panel.updateModal(native.Person);}
            catch(Exception e) {plugin.Warn("Daily summary",e);}
            panel.gameObject.SetActive(false);
            Touch(Native.player);
        }
    }

    // Every screen in the game closes on Escape. Unity won't say who's listening, so keep a list.
    static class EscapeKey
    {
        internal static readonly List<Action<InputAction.CallbackContext>> listeners=new List<Action<InputAction.CallbackContext>>();

        [HarmonyPatch(typeof(InputProvider),"add_OnEscape")]
        static class Added
        {
            static void Postfix(Action<InputAction.CallbackContext> value)=>listeners.Add(value);
        }

        [HarmonyPatch(typeof(InputProvider),"remove_OnEscape")]
        static class Removed
        {
            static void Postfix(Action<InputAction.CallbackContext> value)=>listeners.Remove(value);
        }
    }
}
