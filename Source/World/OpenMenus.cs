using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LlamaCoop
{
    // The game stops everything behind an open menu. Let someone else move the animals and townspeople meanwhile.
    internal sealed partial class Session
    {
        const float shortMenu=1; // seconds
        const float askAgain=5; // the next person may have a menu open too
        float frozen,nextYield;

        void YieldArea()
        {
            if(Time.timeScale>0 || paused)
            {
                frozen=0;
                nextYield=0;
                return;
            }
            if(Now<nextYield || simulation!=Me || Watching || !people.Any(p=>p.Key!=Me && p.Value.area==area && !p.Value.watching))return;
            if(frozen==0)frozen=Now;
            if(Now-frozen<shortMenu)return;
            nextYield=Now+askAgain;
            AskHost(new Parcel{op="busy",area=area,epoch=epoch});
        }

        [FromGuest("busy")]
        void Yield(string who,Parcel m)
        {
            if(people[who].area!=m.area || !rooms.Owns(m.area,who,m.epoch) || !rooms.Pass(m.area,who))return;
            if(routes.Waiting(who,m.area,new List<WaitPoint>(),native.Clock))Broadcast(new Parcel{op="routes",data=routes.Snapshot()});
            Handoff(m.area);
        }
    }
}
