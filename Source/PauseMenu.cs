using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(SettingsMenu),"Open")]
    static class PauseMenu
    {
        static void Postfix(SettingsMenu __instance)
        {
            var s=Plugin.Current;
            if(s!=null && s.running && !__instance.isMainMenu && __instance.gameObject.activeInHierarchy)s.plugin.ui.AddToPauseMenu(__instance);
        }
    }

    // The game's own button would leave without waiting for the last changes.
    [HarmonyPatch(typeof(SettingsMenu),"ConfirmIfMainMenu")]
    static class LeaveFromPauseMenu
    {
        static bool Prefix(SettingsMenu __instance)
        {
            var s=Plugin.Current;
            if(s==null || !s.running || __instance.isMainMenu)return true;
            __instance.Close(default);
            s.plugin.ui.Leave();
            return false;
        }
    }

    // The game steps through these buttons by number. Ours sits between Controls and Save.
    [HarmonyPatch]
    static class PauseMenuKeys
    {
        const int controls=7,save=8,mainMenu=9,ours=12;

        static bool Moves(SettingsMenu menu) => Button(menu) && menu.gameObject.activeInHierarchy;
        static Button Button(SettingsMenu menu)
        {
            if(menu.isMainMenu || Plugin.Current?.running!=true)return null;
            var row=menu.controls.transform.parent.Find(CoopMenu.pauseButton);
            return row?row.GetComponent<Button>():null;
        }

        static bool Go(SettingsMenu menu,ref int section,int next,Selectable button)
        {
            AccessTools.Method(typeof(SettingsMenu),"BeginArrowInput").Invoke(menu,null);
            section=next;
            button.Select();
            return false;
        }

        static bool CanSave(SettingsMenu menu) => (bool)AccessTools.Method(typeof(SettingsMenu),"SaveAllowed").Invoke(menu,null);

        [HarmonyPatch(typeof(SettingsMenu),"ClickDown"),HarmonyPrefix]
        static bool Down(SettingsMenu __instance,ref int ___curSection)
        {
            if(!Moves(__instance))return true;
            if(___curSection==controls)return Go(__instance,ref ___curSection,ours,Button(__instance));
            if(___curSection!=ours)return true;
            return CanSave(__instance)?Go(__instance,ref ___curSection,save,__instance.save):Go(__instance,ref ___curSection,mainMenu,__instance.mainMenu);
        }

        [HarmonyPatch(typeof(SettingsMenu),"ClickUp"),HarmonyPrefix]
        static bool Up(SettingsMenu __instance,ref int ___curSection)
        {
            if(!Moves(__instance))return true;
            if(___curSection==ours)return Go(__instance,ref ___curSection,controls,__instance.controls);
            if(___curSection==save || ___curSection==mainMenu && !CanSave(__instance))return Go(__instance,ref ___curSection,ours,Button(__instance));
            return true;
        }

        [HarmonyPatch(typeof(SettingsMenu),"Select"),HarmonyPrefix]
        static bool Press(SettingsMenu __instance,int ___curSection)
        {
            if(___curSection!=ours || !Moves(__instance))return true;
            __instance.Unsubscribe();
            Button(__instance).onClick.Invoke();
            return false;
        }
    }

    // Select opens the co-op menu. The map is still in the game's own menu.
    [HarmonyPatch(typeof(PlayerMovement),"OpenPlayerMenuMap")]
    static class SelectButton
    {
        static bool Prefix() => Plugin.Current?.running!=true || UnityEngine.InputSystem.Gamepad.current?.selectButton.isPressed!=true;
    }

    internal sealed partial class CoopMenu
    {
        internal const string pauseButton="Multiplayer";
        TMP_Text titleText,pauseText;

        // These two stay on the screen when someone picks another language.
        void Retitle()
        {
            foreach(var text in new[]{titleText,pauseText})if(text)text.text=Language.Say(pauseButton);
        }

        internal void AddToPauseMenu(SettingsMenu menu)
        {
            const float squeeze=.92f; // leaves room for one more at the bottom
            var column=menu.controls.transform.parent;
            if(column.Find(pauseButton)){Retitle();return;}
            var open=Object.Instantiate(menu.controls,column);
            open.name=pauseButton;
            open.onClick=new Button.ButtonClickedEvent();
            open.onClick.AddListener(()=>{menu.Close(default);Main();});
            pauseText=open.GetComponentInChildren<TMP_Text>(true);
            if(pauseText.TryGetComponent(out LocalizedText controls))controls.enabled=false;
            Retitle();
            var rows=new[]{menu.rescue,menu.accessibility,menu.controls,open,menu.save,menu.mainMenu,menu.quit};
            var first=rows[0].transform.localPosition;
            float step=(menu.save.transform.localPosition.y-menu.controls.transform.localPosition.y)*squeeze;
            for(int i=0;i<rows.Length;i++)
            {
                var spot=rows[i].transform.localPosition;
                spot.y=first.y+step*i;
                rows[i].transform.localPosition=spot;
            }
            open.transform.SetSiblingIndex(menu.save.transform.GetSiblingIndex());
        }

        internal void Leave()
        {
            var s=Plugin.Current;
            if(s==null)return;
            int guests=s.people.Count-1;
            if(!s.running){s.LeaveFarm();return;}
            Begin(!s.Hosting?"Leave this farm?":guests==0?"Save and close the farm?":
                "Close the farm? "+(guests==1?"1 player":guests+" players")+" will be disconnected.");
            Option("Cancel",Hide);
            Option(s.Hosting?"Save and close farm":"Leave farm",s.LeaveFarm);
            Show();
        }
    }
}
