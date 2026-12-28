using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [DefaultExecutionOrder(100)]
    sealed class Classroom:MonoBehaviour
    {
        [HarmonyPatch(typeof(CharacterManager),"SetupCharactersInScene")]
        static class Enter
        {
            static void Postfix(CharacterManager __instance,SceneController ___sceneController)
            {
                if(Plugin.Current?.running!=true || !___sceneController || ___sceneController.ActiveSceneVirtualName()!="Building#School")return;
                if(!__instance.TryGetComponent(out Classroom _))__instance.gameObject.AddComponent<Classroom>();
            }
        }

        readonly List<GenericCharacter> turns=new List<GenericCharacter>();
        readonly List<GenericCharacter> speaking=new List<GenericCharacter>();
        readonly List<Rect> taken=new List<Rect>();
        readonly List<Renderer> parts=new List<Renderer>();
        readonly List<Renderer> hidden=new List<Renderer>();
        readonly List<Renderer> wait=new List<Renderer>();
        float next;

        static bool Talking(GenericCharacter c)=>c && c.isActiveAndEnabled && c.speechBubble && c.speechBubble.activeInHierarchy;

        void Speak(GenericCharacter c)
        {
            // Long lines add two more sprites under the text.
            c.speechBubble.GetComponentsInChildren(false,parts);
            if(parts.Count==0)return;
            var box=parts[0].bounds;
            for(int i=1;i<parts.Count;i++)
                if(parts[i].enabled)box.Encapsulate(parts[i].bounds);
            var rect=Rect.MinMaxRect(box.min.x,box.min.y,box.max.x,box.max.y);
            foreach(var other in taken)
            {
                if(!other.Overlaps(rect))continue;
                wait.AddRange(parts);
                return;
            }
            taken.Add(rect);
            speaking.Add(c);
        }

        void LateUpdate()
        {
            var s=Plugin.Current;
            if(s?.running!=true || s.area!="Building#School")
            {
                Restore();
                return;
            }

            // The class changes lines every five seconds. Give anyone we covered up first dibs.
            if(Time.time>=next)
            {
                foreach(var c in speaking)if(turns.Remove(c))turns.Add(c);
                next=Time.time+5;
            }
            for(int i=turns.Count-1;i>=0;i--)if(!Talking(turns[i]))turns.RemoveAt(i);
            foreach(var c in Townsfolk.present)if(Talking(c) && !turns.Contains(c))turns.Add(c);
            taken.Clear();
            speaking.Clear();
            // Keep the interaction icon visible when the player walks up to a desk.
            foreach(var c in turns)if(c.playerInRange)Speak(c);
            foreach(var c in turns)if(!c.playerInRange)Speak(c);

            Restore();
            // Turning off the bubble stops its dialogue coroutine.
            foreach(var r in wait)
            {
                if(r.forceRenderingOff)continue;
                r.forceRenderingOff=true;
                hidden.Add(r);
            }
            wait.Clear();
        }

        void Restore()
        {
            for(int i=hidden.Count-1;i>=0;i--)
            {
                var r=hidden[i];
                if(r && wait.Contains(r))continue;
                if(r)r.forceRenderingOff=false;
                hidden.RemoveAt(i);
            }
        }

        void OnDisable()=>Restore();
    }
}
