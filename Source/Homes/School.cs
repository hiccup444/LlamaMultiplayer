using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    static class School
    {
        const string school="Building#School";
        const int desks=4;
        static readonly Vector2[] places={
            new Vector2(24.53f,1.28f),new Vector2(20.11f,1.32f),new Vector2(26.04f,1.34f),new Vector2(24.70f,-.70f),

            // Around Aliyah, leaving a path between the desks and the door.
            new Vector2(19.10f,-2.9f),new Vector2(20.24f,-2.9f),new Vector2(22.65f,-2.9f),
            new Vector2(23.80f,-2.9f),new Vector2(18.95f,1.28f),new Vector2(18.95f,-.75f),

            // Upstairs, skip Robert's spot and the stairs.
            new Vector2(4.50f,9.22f),new Vector2(5.60f,9.22f),new Vector2(6.70f,9.22f),new Vector2(8.90f,9.22f),
            new Vector2(11.30f,9.22f),new Vector2(12.45f,9.22f),new Vector2(13.60f,9.22f),

            // Both sides of the lobby. Keep the entrance and cross aisle clear.
            new Vector2(4.90f,.40f),new Vector2(6.05f,.40f),new Vector2(13.65f,.40f),new Vector2(14.80f,.40f),
            new Vector2(4.90f,-2.8f),new Vector2(6.05f,-2.8f),new Vector2(7.20f,-2.8f),
            new Vector2(12.40f,-2.8f),new Vector2(13.55f,-2.8f),new Vector2(14.70f,-2.8f),
            new Vector2(6.05f,-3.95f),new Vector2(7.20f,-3.95f),
            new Vector2(12.40f,-3.95f),new Vector2(13.55f,-3.95f),new Vector2(14.70f,-3.95f)
        };

        // Keep each child's usual seat where possible, then fill the empty desks.
        internal static void Seats(List<Youngster> kids)
        {
            var classmates=new int[desks];
            int used=0;
            foreach(var kid in kids)
            {
                if(kid.age<160)continue;
                kid.afterSchool=classmates[kid.personality]++;
                int bit=1<<kid.personality;
                if((used&bit)==0)kid.seat=kid.personality;
                else kid.seat=-1;
                used|=bit;
            }
            int next=0;
            foreach(var kid in kids)
            {
                if(kid.seat!=-1)continue;
                while(next<desks && (used&(1<<next))!=0)next++;
                kid.seat=next++;
            }
        }

        internal static void Route(Youngster kid,ref List<CharacterPath> paths,ref string[] times)
        {
            if(kid.bed!=kid.personality)NurseryBeds.Move(kid,ref paths);
            if(kid.door>0)SpouseWalk.Move(kid.door,ref paths,ref times);
            if(kid.age<160)return;

            // Leave time to walk from the front door to the far end of the nursery.
            int bedtime=System.Array.IndexOf(times,"23:50");
            if(bedtime>0 && Homes.Parse(paths[bedtime].scene)>=0 && string.CompareOrdinal(times[bedtime-1],"23:40")<0)
            {
                times=(string[])times.Clone();
                times[bedtime]="23:40";
            }

            paths=new List<CharacterPath>(paths);
            for(int i=0;i<paths.Count-1;i++)
            {
                var arrive=paths[i];
                var leave=paths[i+1];
                if(arrive.scene!=leave.scene || !arrive.dest || !leave.src)continue;
                bool sameSpot=arrive.FinalDest()==leave.SrcLocation();
                Vector2 at;
                if(arrive.scene==school)
                {
                    if(kid.seat==kid.personality || kid.seat>=places.Length)continue;
                    at=places[kid.seat];
                }
                else if(arrive.scene=="Building#Library")at=AfterSchool.Library(kid.afterSchool);
                else if(arrive.scene=="MainScene" && (sameSpot || arrive.walkAround))
                    at=AfterSchool.Town(kid,arrive,leave);
                else continue;

                paths[i]=arrive=(CharacterPath)arrive.Clone();
                arrive.goBeyondDestBy=at-arrive.dest.value;
                // One child walks back from the other end of the street.
                if(sameSpot)
                {
                    paths[i+1]=leave=(CharacterPath)leave.Clone();
                    leave.startBeyondSrcBy=at-leave.src.value;
                }
                if(arrive.scene==school && kid.seat>=desks)
                {
                    arrive.anim=arrive.speechAnim="";
                    float middle=at.x<16?10:21.5f;
                    arrive.faceDirectionAtDest=at.x<middle?Direction.Right:Direction.Left;
                    arrive.speechText=System.Array.Empty<string>();
                }
            }
        }
    }
}
