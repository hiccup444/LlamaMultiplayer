using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace LlamaCoop
{
    static partial class NurseryBeds
    {
        static Aisle aisle;

        [HarmonyPatch(typeof(Children),"Start")]
        static class Walk
        {
            static void Prefix(Children __instance)
            {
                if(Plugin.Current?.homes==null || Homes.Level(Homes.Inside)<2 ||
                    !__instance.TryGetComponent(out Seeker seeker))return;
                // Looking a full tile ahead cuts across the corner of the next bed.
                if(__instance.TryGetComponent(out AIPath ai))ai.pickNextWaypointDist=Mathf.Min(.45f,ai.pickNextWaypointDist);
                seeker.preProcessPath+=AvoidBeds;
            }

            static void AvoidBeds(Path path)=>path.traversalProvider??=aisle;
        }

        // A pillow is a destination, so the bed has to stay reachable.
        sealed class Aisle:ITraversalProvider
        {
            readonly int used;

            internal Aisle(int used)=>this.used=used;

            public bool CanTraverse(Path path,GraphNode node)=>DefaultITraversalProvider.CanTraverse(path,node);

            public uint GetTraversalCost(Path path,GraphNode node)
            {
                uint cost=DefaultITraversalProvider.GetTraversalCost(path,node);
                Vector3 at=(Vector3)node.position;
                if(at.y<10 || at.y>20 || at.x<11 || at.x>27)return cost;
                for(int i=0;i<beds.Length;i++)
                {
                    if(i>=builtIn && (used&(1<<i))==0)continue;
                    var bed=beds[i];
                    float x=at.x-bed.x,y=at.y-bed.y;
                    if(Mathf.Abs(x)<1.1f && y>-2.5f && y<1.8f)return cost+30000;
                    // Turn into the aisle before the first headboard.
                    if(i>=builtIn && x>-2 && x<-1 && y>1 && y<1.8f)cost+=1000;
                }
                return cost;
            }
        }
    }
}
