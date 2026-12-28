using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(MailBoxController),"checkAlert")]
    static class Mailboxes
    {
        static readonly MailBoxController[] boxes=new MailBoxController[Homes.Count+1];
        static int last=-1;
        static bool checkedStreet;

        internal static void Tick()
        {
            if(!Street.Ready)return;
            if(!checkedStreet)
            {
                var original=Object.FindFirstObjectByType<MailBoxController>();
                if(!original)return;
                checkedStreet=true;
                boxes[0]=original;
                for(int i=1;i<boxes.Length;i++)
                {
                    var box=Object.Instantiate(original,Street.Mail(i),original.transform.rotation,original.transform.parent);
                    box.name="Mailbox "+i;
                    boxes[i]=box;
                }
            }
            if(last!=Homes.Mine)
            {
                last=Homes.Mine;
                boxes[0].checkAlert();
            }
        }

        internal static int Number(MailBoxController box)
        {
            for(int i=1;i<boxes.Length;i++)if(boxes[i]==box)return i;
            return 0;
        }

        // Several vanilla events refresh just the first mailbox in the scene.
        static void Postfix(MailBoxController __instance)
        {
            if(!checkedStreet)return;
            int mine=Homes.Mine;
            for(int i=0;i<boxes.Length;i++)
                if(boxes[i] && boxes[i].alert)boxes[i].alert.SetActive(i==mine && __instance.mailbox.unread>0);
        }

        internal static void Clear()
        {
            for(int i=1;i<boxes.Length;i++)
                if(boxes[i])Object.Destroy(boxes[i].gameObject);
            System.Array.Clear(boxes,0,boxes.Length);
            last=-1;
            checkedStreet=false;
        }
    }
}
