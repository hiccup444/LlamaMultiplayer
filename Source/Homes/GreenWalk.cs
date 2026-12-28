using System.Collections.Generic;
using UnityEngine;
using Pathfinding;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        bool roadOpen=true;
        EventName lastEvent;
        internal bool WalksOpen=>roadOpen && (native.Clock.curEvent?.eventName??EventName.NONE)==EventName.NONE;

        // Indoors we still need the same schedule for map pins and arrivals.
        internal void CheckRoad(GridGraph grid)
        {
            GraphNode At(Vector2 point)
            {
                var node=grid?.GetNearest(point,NNConstraint.Default).node;
                return node!=null && node.Walkable && ((Vector2)(Vector3)node.position-point).sqrMagnitude<.5f?node:null;
            }
            var from=At(Street.FarmEntry);
            bool connected=from!=null && from.Area==At(Street.WaterEntry)?.Area &&
                from.Area==At(GreenWalk.bench)?.Area && from.Area==At(GreenWalk.gazebo)?.Area;
            if(roadOpen==connected)return;
            roadOpen=connected;
            schedules=true;
        }

        void CheckHoliday()
        {
            var today=native.Clock.curEvent?.eventName??EventName.NONE;
            if(today==lastEvent)return;
            lastEvent=today;
            schedules=true;
        }
    }

    static class GreenWalk
    {
        internal static readonly Vector2 bench=Street.Point(976,515);
        internal static readonly Vector2 gazebo=Street.Point(768,548);

        // Only borrow time from a long stop. Keep the next appointment and the original arrival animation.
        internal static void Through(CharacterInfo npc,ref List<CharacterPath> paths,ref string[] times)
        {
            if(paths==null || times==null || times.Length!=paths.Count || !string.IsNullOrEmpty(npc.specialEventId))return;
            switch(npc.id)
            {
                case 35: // Henry
                    Pass(ref paths,ref times,"ArjunHouse","FountainBench","08:00","10:00",false,"08:30","09:10");
                    break;
                case 10: // Mei
                    Pass(ref paths,ref times,"Dessert","NatashaBoat","13:20","16:50",true,"14:00","15:20",gazebo,"14:40");
                    break;
                case 11: // Clara
                    Pass(ref paths,ref times,"Souvenir","FountainBench","17:30","20:30",false,"18:20","19:30",bench,"19:00");
                    break;
            }
        }

        static void Pass(ref List<CharacterPath> paths,ref string[] times,string src,string dest,string leave,string next,
            bool fromFarm,string enter,string exit,Vector2? stop=null,string resume=null)
        {
            int i=System.Array.IndexOf(times,leave);
            if(i<0 || i+1>=times.Length || times[i+1]!=next)return;
            var leg=paths[i];
            if(leg?.scene!="MainScene" || !leg.src || !leg.dest || leg.src.name!=src || leg.dest.name!=dest)return;

            var start=fromFarm?Street.FarmTurn:Street.WaterTurn;
            var end=fromFarm?Street.WaterTurn:Street.FarmTurn;
            var here=fromFarm?Street.FarmEntry:Street.WaterEntry;
            var there=fromFarm?Street.WaterEntry:Street.FarmEntry;
            var hours=new List<string>(times);
            paths=new List<CharacterPath>(paths);
            paths[i]=Street.Leg(leg.src,leg.SrcLocation(),start,30);
            hours.Insert(++i,enter);
            if(stop.HasValue)
            {
                var rest=Street.Leg(leg.src,here,stop.Value,20);
                rest.faceDirectionAtDest=Direction.Down;
                if(stop==bench)rest.anim="sit";
                paths.Insert(i,rest);
                hours.Insert(++i,resume);
                here=stop.Value;
            }
            paths.Insert(i,Street.Leg(leg.src,here,there,stop==bench?30:40));
            hours.Insert(++i,exit);
            var final=(CharacterPath)leg.Clone();
            final.startBeyondSrcBy=end-leg.src.value;
            paths.Insert(i,final);
            times=hours.ToArray();
        }
    }
}
