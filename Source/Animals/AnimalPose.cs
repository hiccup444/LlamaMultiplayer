using HarmonyLib;
using UnityEngine;

namespace LlamaCoop
{
    static class AnimalPose
    {
        static readonly int x=Animator.StringToHash("X"),y=Animator.StringToHash("Y");
        static readonly int follow=Animator.StringToHash("Follow"),rest=Animator.StringToHash("Rest");

        // Idle animals can face diagonally, or have both axes at zero.
        static int Axis(float value) => value<0 ? 2 : value>0 ? 1 : 0;
        static int Direction(int bits) => (bits&3)==2 ? -1 : bits&1;

        internal static byte Read(GenericAnimal animal)
        {
            var anim=animal.anim;
            int pose=(int)animal.currentState;
            if(!anim)return (byte)pose;
            if(anim.GetBool(follow))pose|=4;
            if(animal.animalTrait.type!=Type.Fish && anim.GetBool(rest))pose|=8;
            return (byte)(pose | Axis(anim.GetFloat(x))<<4 | Axis(anim.GetFloat(y))<<6);
        }

        internal static byte Walk(Animator anim,Vector2 delta)
        {
            // Same quarter turn threshold as GenericAnimal.changeAnim.
            bool horizontal=anim && anim.GetFloat(x)!=0
                ? Mathf.Abs(delta.y)<=Mathf.Abs(delta.x)*1.25f
                : Mathf.Abs(delta.x)>Mathf.Abs(delta.y)*1.25f;
            int direction=horizontal?Axis(delta.x)<<4:Axis(delta.y)<<6;
            return (byte)((int)AnimalStates.walk | 4 | direction);
        }

        internal static void Apply(GenericAnimal animal,byte pose,Vector2 motion)
        {
            var anim=animal.anim;
            if(!anim || !anim.isActiveAndEnabled)return;
            animal.currentState=(AnimalStates)(pose&3);
            bool moving=(pose&4)!=0,sleeping=(pose&8)!=0;
            if(anim.GetBool(follow)!=moving)
            {
                anim.SetBool(follow,moving);
                animal.SetGearSocketFollow(moving);
            }
            if(animal.animalTrait.type!=Type.Fish && anim.GetBool(rest)!=sleeping)
            {
                anim.SetBool(rest,sleeping);
                animal.SetGearSocketRest(sleeping);
            }
            if(motion.sqrMagnitude>0)
            {
                animal.changeAnim(motion);
                return;
            }
            int dx=Direction(pose>>4),dy=Direction(pose>>6);
            if(anim.GetFloat(x)!=dx || anim.GetFloat(y)!=dy)
                animal.SetAnimFloat(new Vector2(dx,dy));
        }
    }

    internal sealed partial class Session
    {
        internal bool FollowingPose(GenericAnimal animal)
        {
            if(!running || Watching || simulation==null || animal.ridden || animal.animalTrait==null || animal.animalTrait.follow)return false;
            if(simulation==Me && Leader(animal.animalTrait.id)==null)return false;
            if(local.Driven(animal))return true;
            // A guest's copy shouldn't wander back on screen between updates.
            var pet=animal.animalTrait;
            return area=="MainScene" && animal.curAnimals==native.game.objects[Native.herd] &&
                pet!=null && !pet.characterOwned && !pet.wild && !pet.follow;
        }
    }

    // Wandering uses MovePosition directly, even with the pathfinder off.
    [HarmonyPatch(typeof(GenericAnimal),"FixedUpdate")]
    static class RemoteAnimal
    {
        static bool Prefix(GenericAnimal __instance)
        {
            if(Plugin.Current?.FollowingPose(__instance)!=true)return true;
            if(__instance.target && __instance.currentState!=AnimalStates.eat)__instance.updatePlayerInRange();
            return false;
        }
    }

    [HarmonyPatch(typeof(FishScript),"FixedUpdate")]
    static class RemoteFish
    {
        static bool Prefix(FishScript __instance) => Plugin.Current?.FollowingPose(__instance)!=true;
    }
}
