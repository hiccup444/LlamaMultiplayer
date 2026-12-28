using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(InteractableEntity),"OnInteract")]
    static class FarmMailbox
    {
        const string wrongBox="Your mail is at your house.";
        static bool reading;

        static bool Prefix(InteractableEntity __instance)
        {
            var s=Plugin.Current;
            if(reading || s==null || !s.running || s.area!="MainScene" || !__instance.TryGetComponent<MailBoxController>(out var box))return true;
            int slot=Mailboxes.Number(box);
            if(slot==Homes.Mine && s.plugin.notice==wrongBox)s.plugin.notice=null;
            if(slot==0 && s.Unclaimed().Any())
            {
                if(!s.plugin.ui.open && !s.Watching)s.plugin.ui.LostAndFound(s,__instance);
                return false;
            }
            if(slot!=Homes.Mine)
            {
                s.plugin.Note(wrongBox);
                return false;
            }
            return true;
        }

        internal static void Read(InteractableEntity box)
        {
            if(!box)return;
            reading=true;
            try{box.OnInteract();}
            finally{reading=false;}
        }
    }

    internal sealed partial class CoopMenu
    {
        internal void LostAndFound(Session s,InteractableEntity box)
        {
            Begin("Lost and found");
            if(Homes.Mine==0)Option("Read mail",()=>{
                Hide();
                if(Plugin.Current==s && s.running && !s.Watching)FarmMailbox.Read(box);
            });
            foreach(var drop in s.Unclaimed())
            {
                var item=s.native.Bag.itemDictionaryx.TryGet(drop.item);
                if(!item)continue;
                string id=drop.id;
                Option(item.DisplayName+"  x"+drop.quantity,()=>{
                    Hide();
                    if(Plugin.Current==s && box)s.Collect(id);
                });
            }
            Option("Back",Hide);
            Show();
        }
    }
}
