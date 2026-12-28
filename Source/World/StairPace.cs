using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    [HarmonyPatch(typeof(GenericCharacter), nameof(GenericCharacter.GoOnStairs))]
    static class FirstStep
    {
        static void Prefix(GenericCharacter __instance) => Plugin.Current?.AtFirstStep(__instance);
    }

    [HarmonyPatch(typeof(Stairs), "SmoothStep")]
    sealed class StairPace
    {
        static readonly ConditionalWeakTable<GenericCharacter, StairPace> walks = new ConditionalWeakTable<GenericCharacter, StairPace>();
        float next;

        static void Prefix(Transform target, ref float duration)
        {
            var s = Plugin.Current;
            if (s == null || !s.running || s.people.Count < 2 || !target) return;
            if (!target.TryGetComponent(out GenericCharacter actor) || !actor.onStairs) return;

            // A slow frame can cost a whole extra frame on every step.
            var walk = walks.GetOrCreateValue(actor);
            float now = s.Unpaused;
            if (Math.Abs(walk.next - now) > duration) walk.next = now;
            walk.next += duration;
            duration = Mathf.Max(duration * .5f, walk.next - now - Time.deltaTime * .5f);
        }
    }
}
