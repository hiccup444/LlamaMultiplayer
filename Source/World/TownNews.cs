using UnityEngine;

namespace LlamaCoop
{
    // Tomorrow's gossip includes lottery wins and new breeds, but each game only remembers its own.
    internal sealed partial class Session
    {
        int lotteryNews,breedNews,legendaryNews; // the days everyone already knows about
        string breedInNews;

        void KnowNews()
        {
            lotteryNews=DayUpdater.lotteryWinDay;
            breedNews=DayUpdater.newBreedDay;
            legendaryNews=DayUpdater.legendaryDay;
            breedInNews=DayUpdater.newBreed;
        }

        void ShareNews()
        {
            if(lotteryNews==DayUpdater.lotteryWinDay && breedNews==DayUpdater.newBreedDay &&
                legendaryNews==DayUpdater.legendaryDay && breedInNews==DayUpdater.newBreed)return;
            KnowNews();
            var news=new Parcel{op="townNews",count=lotteryNews,pose=breedNews,run=legendaryNews,name=breedInNews};
            if(Hosting)Broadcast(news);
            else{news.op="news";AskHost(news);}
        }

        // The host passes it on with its own next check.
        [FromGuest("news")]
        void HearNews(string who,Parcel m)
        {
            int today=native.Clock.days;
            if(m.count<=today && m.pose<=today && m.run<=today)Hear(m);
        }

        [FromHost("townNews",needsFarm:true)]
        void ReadNews(Parcel m)
        {
            Hear(m);
            KnowNews();
        }

        static void Hear(Parcel m)
        {
            DayUpdater.lotteryWinDay=Mathf.Max(DayUpdater.lotteryWinDay,m.count);
            DayUpdater.legendaryDay=Mathf.Max(DayUpdater.legendaryDay,m.run);
            if(m.pose<DayUpdater.newBreedDay || m.name==null)return;
            DayUpdater.newBreedDay=m.pose;
            DayUpdater.newBreed=m.name;
        }
    }
}
