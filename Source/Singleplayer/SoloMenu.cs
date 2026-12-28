using System;
using System.Collections;
using System.Linq;
using Newtonsoft.Json.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Steamworks;
using TMPro;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed class SoloMenu
    {
        readonly Plugin plugin;
        static readonly AccessTools.FieldRef<AccountListCreator,int> visit=
            AccessTools.FieldRefAccess<AccountListCreator,int>("slotSummaryReads");
        AccountListCreator checking;
        int page;
        bool opening;
        const string changed="The save changed. Open the slot again.";

        internal bool Checking(AccountListCreator menu)=>checking==menu && page==visit(menu);

        internal SoloMenu(Plugin plugin) {this.plugin=plugin;}

        string Owner()
        {
            return SteamManager.Initialized?SteamUser.GetSteamID().ToString():null;
        }

        internal bool Select(AccountListCreator menu,int i,float swallowUntil)
        {
            if(Checking(menu))return false;
            if(Time.unscaledTime<swallowUntil || i<0 || i==Native.slot ||
                !menu.accounts.accountDict.ContainsKey(i) || !menu.selectBackground.activeInHierarchy)return true;
            if(opening || Closet.OpeningSlot)return true;
            if(!(PlatformManager.Instance?.GetPlatformService() is PCPlatformService pc))return true;
            try
            {
                string host=Owner();
                if(host==null)return true;
                var layout=Native.Manager(menu).objects.Select(o=>o.GetType().Name+" "+o.name).ToArray();
                checking=menu;
                page=visit(menu);
                Check(menu,new SoloSlot(i,menu.accounts.accountDict[i].name),page,host,layout,pc);
                return false;
            }
            catch(Exception e) {checking=null;plugin.Warn("Checking for a co-op copy",e);return true;}
        }

        bool Here(AccountListCreator menu,int index,int start) => menu && menu.isActiveAndEnabled &&
            menu.selectBackground.activeInHierarchy && checking==menu && page==start && visit(menu)==start &&
            Plugin.Current==null && !plugin.ui.open && menu.accounts.accountDict.ContainsKey(index);

        async void Check(AccountListCreator menu,SoloSlot slot,int start,string host,string[] layout,PCPlatformService pc)
        {
            try
            {
                // The host can get back to the title before the last write finishes.
                await Task.Yield();
                while(plugin.saves.Unfinished && Here(menu,slot.number,start))
                {
                    if(plugin.saves.failing)
                    {
                        checking=null;
                        plugin.Note("The last farm is still saving. Try again in a moment.");
                        return;
                    }
                    await Task.Delay(100);
                }
                var offer=await Task.Run(()=>plugin.saves.FindCopy(slot,host,layout));
                if(offer!=null && Here(menu,slot.number,start) && PCPlatformService.LoadSource(slot.path)==slot.path)
                {
                    var solo=await pc.LoadFile(slot.file);
                    if(solo.LoadResult==LoadResult.Success && Here(menu,slot.number,start))
                    {
                        var rows=JsonUtility.FromJson<ISavableContainer>(solo.Data).JsonStates;
                        int day=(int)JObject.Parse(rows[Native.clock])["days"];
                        menu.StartCoroutine(Ask(menu,slot,offer,day));
                        return;
                    }
                }
            }
            catch(Exception e) {plugin.Warn("Checking for a co-op copy",e);}
            if(Here(menu,slot.number,start))Open(menu,slot.number);
            else if(checking==menu && page==start)checking=null;
        }

        IEnumerator Ask(AccountListCreator menu,SoloSlot slot,SoloOffer offer,int day)
        {
            var popup=menu.confirmationModal.GetComponent<Confirmation>();
            bool? offline=null;
            string text=Language.Say(offer.Question(Application.version));
            string original=Language.Say($"Original Save (Day {day+1})");
            if(plugin.notice==changed)plugin.notice=null;
            menu.selfArrowButtonSet.Unsubscribe();
            menu.selectBackground.SetActive(false);
            menu.confirmationBackground.SetActive(true);
            if(offer.farm!=null)
            {
                // StartOnCancel only guards the right button against a second press.
                float ready=Time.unscaledTime+.35f;
                popup.initiateConfirmation(text,()=>offline=true,
                    ()=>{if(Time.unscaledTime>=ready)offline=false;},null,
                    confirmLabelKey:Language.Say($"Co-op Save (Day {offer.farm.savedDay})"),cancelLabelKey:original,_cancelIsAction:true);
            }
            else popup.initiateConfirmation(text,()=>offline=false,
                null,null,confirmLabelKey:original,cancelLabelKey:Language.Say("Back"));
            popup.StartOnCancel();
            yield return null;
            if(popup && popup.isActiveAndEnabled)
            {
                var restore=FitDays(popup);
                try
                {
                    // Escape closes the question without picking either farm.
                    while(popup && popup.isActiveAndEnabled && menu.confirmationBackground.activeInHierarchy)
                        yield return null;
                }
                finally {restore?.Invoke();}
            }
            if(!Checking(menu))yield break;
            menu.confirmationBackground.SetActive(false);
            menu.selectBackground.SetActive(true);
            checking=null;
            if(Plugin.Current!=null || !menu.accounts.accountDict.ContainsKey(slot.number))yield break;
            if(offline==false)
            {
                Open(menu,slot.number);
                yield break;
            }
            menu.selfArrowButtonSet.Subscribe(null,slot.number);
            if(offline==true)PlayOffline(slot,offer);
        }

        // The game reuses these buttons. The large font puts short lines at the top.
        static Action FitDays(Confirmation popup)
        {
            var left=popup.transform.Find("Cancel")?.GetComponentInChildren<TMP_Text>();
            var right=popup.transform.Find("Confirm")?.GetComponentInChildren<TMP_Text>();
            if(!left || !right)return null;
            var cancel=left.verticalAlignment;
            var confirm=right.verticalAlignment;
            left.verticalAlignment=right.verticalAlignment=VerticalAlignmentOptions.Geometry;
            float Fit(TMP_Text label)
            {
                float width=label.rectTransform.rect.width-label.margin.x-label.margin.z;
                return (width-4)/Mathf.Max(1,label.GetPreferredValues(label.text).x);
            }
            int size=Mathf.FloorToInt(100*Mathf.Min(Fit(left),Fit(right)));
            if(size>0 && size<100)
            {
                left.text=$"<size={size}%>{left.text}</size>";
                right.text=$"<size={size}%>{right.text}</size>";
            }
            return ()=>
            {
                if(left)left.verticalAlignment=cancel;
                if(right)right.verticalAlignment=confirm;
            };
        }

        void PlayOffline(SoloSlot slot,SoloOffer offer)
        {
            try
            {
                if(offer.farm.host!=Owner() || !plugin.saves.StillCurrent(slot,offer))
                    plugin.Note(changed);
                else plugin.Host(offer.farm.id,offlineOwner:offer.farm.host);
            }
            catch(Exception e)
            {
                plugin.Warn("Opening the co-op farm offline",e);
                plugin.Note(changed);
            }
        }

        void Open(AccountListCreator menu,int i)
        {
            checking=null;
            if(!menu || Plugin.Current!=null || !menu.selectBackground.activeInHierarchy)return;
            opening=true;
            try {menu.selectGame(i);}
            finally {opening=false;}
        }
    }
}
