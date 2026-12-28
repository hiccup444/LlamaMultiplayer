using System;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    // Repairs, cobwebs, wild bushes, hidden items and barn doors while someone else is standing there.
    static class Scenery
    {
        static void Toggle(GameObject go,bool visible)
        {
            if(go.activeSelf==visible)return;
            if(!visible){PathGrid.Hide(go);return;}
            go.SetActive(true);
            PathGrid.Added(go);
        }

        [HarmonyPatch(typeof(StatusVisibility),"Start")]
        static class Gate
        {
            static void Postfix(StatusVisibility __instance)
            {
                var gate=__instance;
                StoryObjects.Watch(gate,gate.id,value=>Toggle(gate.gameObject,value==gate.hideWhenActivated),true);
            }
        }

        [HarmonyPatch(typeof(Unlockables),"Start")]
        static class Repair
        {
            static void Postfix(Unlockables __instance)
            {
                var item=__instance;
                var art=item.GetComponent<SpriteRenderer>();
                var broken=art?art.sprite:null;
                var color=art?art.color:Color.white;
                var parts=item.townRepair && item.repairTogether!=null?item.repairTogether:new SpriteRenderer[0];
                var worn=Array.ConvertAll(parts,part=>part?part.sprite:null);
                StoryObjects.Watch(item,item.id,value=>
                {
                    if(!value){item.CheckActive();return;}
                    // The host turned down the change that repaired or cleaned it.
                    if(art){art.sprite=broken;art.color=color;}
                    for(int i=0;i<parts.Length;i++)if(parts[i])parts[i].sprite=worn[i];
                    item.gameObject.SetActive(true);
                    if(item.TryGetComponent<InteractableEntity>(out var prompt))prompt.enabled=true;
                });
            }
        }

        [HarmonyPatch(typeof(InteractableObject),"Start")]
        static class Find
        {
            static readonly Action<InteractableObject> disable=AccessTools.MethodDelegate<Action<InteractableObject>>(
                AccessTools.Method(typeof(InteractableObject),"DisableInteraction"));

            static void Postfix(InteractableObject __instance)
            {
                var item=__instance;
                if(item.disappearOncePickedUp)
                    StoryObjects.Watch(item,item.id,value=>Toggle(item.gameObject,value));
                else if(item.disableInteractionOncePickedUp)
                    StoryObjects.Watch(item,item.id,value=>
                    {
                        if(!value){disable(item);return;}
                        foreach(var trigger in item.GetComponents<Collider2D>())if(trigger.isTrigger)trigger.enabled=true;
                        item.GetComponent<InteractableEntity>().enabled=true;
                    });
            }
        }

        static void Natural(Component item,string id)=>StoryObjects.Watch(item,id,value=>Toggle(item.gameObject,value));

        [HarmonyPatch(typeof(global::Object),"Start")]
        static class Loose
        {
            static void Postfix(global::Object __instance)=>Natural(__instance,__instance.naturalId);
        }

        [HarmonyPatch(typeof(PickableGO),"Start")]
        static class Bush
        {
            static void Postfix(PickableGO __instance)=>Natural(__instance,__instance.naturalId);
        }

        [HarmonyPatch(typeof(Breakable),"Start")]
        static class Tree
        {
            static void Postfix(Breakable __instance)=>Natural(__instance,__instance.naturalId);
        }

        [HarmonyPatch(typeof(GameCartridgePickup),"Start")]
        static class Cartridge
        {
            static readonly Action<GameCartridgePickup> retire=AccessTools.MethodDelegate<Action<GameCartridgePickup>>(
                AccessTools.Method(typeof(GameCartridgePickup),"Retire"));

            static void Postfix(GameCartridgePickup __instance)
            {
                var item=__instance;
                StoryObjects.Watch(item,item.statusId,locked=>
                {
                    if(!locked){retire(item);return;}
                    item.gameObject.SetActive(true);
                    item.enabled=true;
                    if(!item.unlockOnTouch && item.TryGetComponent<InteractableEntity>(out var prompt))prompt.enabled=true;
                });
            }
        }

        [HarmonyPatch(typeof(BarnSwitch),"Start")]
        static class Door
        {
            static readonly AccessTools.FieldRef<BarnSwitch,int> building=AccessTools.FieldRefAccess<BarnSwitch,int>("buildingId");

            static void Postfix(BarnSwitch __instance)
            {
                var door=__instance;
                // The player who opened it lets the animals out.
                StoryObjects.Watch(door,"barnOpen_"+building(door),closed=>
                {
                    if(closed)door.closeBarn();
                    else door.openBarn();
                });
            }
        }
    }
}
