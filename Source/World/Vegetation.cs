using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(CustomTree),"OnBroken")]
    static class Vegetation
    {
        static void Postfix()
        {
            var s=Plugin.Current;
            if(s?.area!="MainScene")return;
            s.Touch(Native.trees);
            s.Touch(Native.fixtures);
            // The wood. Sent on its own, it would survive a rejected chop.
            s.Touch(Native.decor);
        }

        // Vanilla checks the birthday in CustomTree.Start. Someone outside all night misses it.
        internal static void Grow(Native native)
        {
            var state=(TreeState)native.game.objects[Native.trees];
            int oldest=native.Clock.days-3;
            var grown=new HashSet<Vector2>();
            foreach(var pair in state.treeStateDictionary)
            {
                var tree=pair.Value;
                if(tree.state!=LifeState.Young || tree.birthDate>oldest)continue;
                tree.state=LifeState.Grown;
                grown.Add(pair.Key);
            }
            if(grown.Count==0 || Plugin.Current?.area!="MainScene" || SceneTransition.transitionInProgress)return;
            foreach(var tree in UnityEngine.Object.FindObjectsByType<CustomTree>(FindObjectsSortMode.None))
                if(tree.treeState==state && tree.didStart && grown.Contains(tree.transform.position))
                    tree.UpdateTreeData();
        }

        internal static void Apply(TreeState state,string json)
        {
            // Loading into the same dictionary would change the trees' old states before we compare them.
            state.treeStateDictionary=new DictionaryOfVectorToTree();
            JsonUtility.FromJsonOverwrite(json,state);
            if(Plugin.Current?.area!="MainScene" || SceneTransition.transitionInProgress)return;
            foreach(var tree in UnityEngine.Object.FindObjectsByType<CustomTree>(FindObjectsSortMode.None))
            {
                if(tree.treeState!=state || !tree.didStart)continue;
                var next=state.GetTreeData(tree.transform.position);
                var old=tree.treeData;
                tree.treeData=next;
                if(next!=null && (old==null || old.state!=next.state || old.birthDate!=next.birthDate))
                    tree.UpdateTree();
            }
        }
    }
}
