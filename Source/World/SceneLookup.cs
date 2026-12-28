using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    // Unity checks every component in the scene for each search. On a full farm that takes several milliseconds.
    static class SceneLookup
    {
        static readonly Dictionary<System.Type,Component> found=new Dictionary<System.Type,Component>();

        internal static T One<T>() where T:Component
        {
            if(found.TryGetValue(typeof(T),out var known) && known && known.gameObject.activeInHierarchy)return (T)known;
            var live=UnityEngine.Object.FindFirstObjectByType<T>();
            found[typeof(T)]=live;
            return live;
        }
    }
}
