using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(SelectedItemDetails),"SetItemInfo")]
    static class InventoryActions
    {
        static void Postfix(SelectedItemDetails __instance,bool preview)
        {
            var s=Plugin.Current;
            var info=__instance;
            if(s==null || !s.running || !info.actionMenu || !info.playerInformation ||
                info.inventory!=s.native.Bag || !info.playerInformation.inventoryListView.activeInHierarchy)return;

            var row=info.actionMenu.GetComponent<DropButton>();
            if(!row)row=info.actionMenu.gameObject.AddComponent<DropButton>();
            row.Show(info,preview);
        }
    }

    internal sealed class DropButton : MonoBehaviour
    {
        SelectedItemDetails info;
        Button drop;
        TMP_Text caption;
        RectTransform[] actions;
        float left,right,width;
        Vector2[] positions,sizes,labelSizes;

        void Setup(SelectedItemDetails details)
        {
            info=details;
            var menu=info.actionMenu;
            var hold=(RectTransform)menu.holdText.transform.parent;
            var use=(RectTransform)menu.useText.transform.parent;
            var trash=(RectTransform)menu.trashText.transform.parent;
            width=hold.rect.width;
            left=hold.anchoredPosition.x-width/2;
            right=trash.anchoredPosition.x+width/2;

            drop=Instantiate(hold.GetComponent<Button>(),transform,false);
            drop.name="Drop";
            drop.transform.SetSiblingIndex(trash.GetSiblingIndex());
            drop.onClick=new Button.ButtonClickedEvent();
            drop.onClick.AddListener(Choose);
            caption=drop.GetComponentInChildren<TMP_Text>(true);
            if(caption.TryGetComponent(out LocalizedText loc))loc.enabled=false;
            actions=new[]{hold,use,(RectTransform)drop.transform,trash};
            positions=System.Array.ConvertAll(actions,r=>r.anchoredPosition);
            sizes=System.Array.ConvertAll(actions,r=>r.sizeDelta);
            labelSizes=System.Array.ConvertAll(actions,r=>r.GetComponentInChildren<TMP_Text>(true).rectTransform.sizeDelta);
        }

        internal void Show(SelectedItemDetails details,bool preview)
        {
            if(!drop)Setup(details);
            bool allowed=WorldItems.Allowed(info.item) && info.itemDetails && !info.itemDetails.isInventoryPicker;
            drop.gameObject.SetActive(allowed);
            if(!allowed)
            {
                for(int i=0;i<actions.Length;i++)
                {
                    var r=actions[i];
                    r.anchoredPosition=positions[i];
                    r.sizeDelta=sizes[i];
                    r.GetComponentInChildren<TMP_Text>(true).rectTransform.sizeDelta=labelSizes[i];
                }
                return;
            }
            caption.text=Language.Say("Drop");
            int count=0;
            foreach(var r in actions)if(r.gameObject.activeSelf)count++;
            float extra=count==4?4:0;
            float room=right-left+extra*2;
            float w=count==4 ? (room-24)/4 : width;
            float stride=count>1 ? (room-w)/(count-1) : 0;
            float x=left-extra+w/2;
            foreach(var r in actions)
            {
                if(!r.gameObject.activeSelf)continue;
                r.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,w);
                r.anchoredPosition=new Vector2(x,r.anchoredPosition.y);
                var text=r.GetComponentInChildren<TMP_Text>();
                text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,w-1);
                x+=stride;
            }

            // The game builds this list again on every selection. Trash is always last.
            if(preview)return;
            info.buttons.Insert(info.buttons.Count-1,drop);
            if(info.buttons.Count==2)EventSystem.current.SetSelectedGameObject(drop.gameObject);
        }

        void Choose()
        {
            var s=Plugin.Current;
            if(s==null || !s.running || !info.itemDetails || !info.item || !isActiveAndEnabled)return;
            var canvas=info.playerInformation.CanvasController.GetComponent<CanvasController>();
            if(canvas.confirmation.activeInHierarchy || canvas.notification.activeInHierarchy)return;
            var item=info.item;
            string id=info.itemDetails.itemInstanceId??"";
            int count=Mathf.Min(9999,(int)info.inventory.CountOf(item,id));
            if(count<1)return;
            if(count==1)
            {
                s.Drop(item,id,1);
                return;
            }
            canvas.InitiateQuantityConfirmation(Language.Say("Drop "+item.DisplayName+"? ("+count+" in bag)"),count,0,
                amount=>{
                    if(this && isActiveAndEnabled && s==Plugin.Current && info.item==item && info.itemDetails &&
                        (info.itemDetails.itemInstanceId??"")==id)s.Drop(item,id,amount);
                },confirmLabelKey:"ui.confirm",showPrice:false);
        }
    }
}
