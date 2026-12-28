using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(PickableGO),"PickBlossom")]
    static class Fruit
    {
        static void Postfix()=>Plugin.Current?.Touch(Native.items);

        internal static void Refresh()
        {
            if(SceneTransition.transitionInProgress)return;
            foreach(var bush in UnityEngine.Object.FindObjectsByType<PickableGO>(FindObjectsSortMode.None))
                if(bush.isActiveAndEnabled && bush.pickableItem && bush.curTime && bush.didStart)
                    bush.UpdateBlossoms();
        }
    }
}
