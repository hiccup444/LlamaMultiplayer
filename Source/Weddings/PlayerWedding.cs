using System.Collections.Generic;

namespace LlamaCoop
{
    internal enum Vows { Loading, Welcome, Question, Interruption, Answer, Married, End }

    internal sealed class PlayerWedding
    {
        internal readonly Ceremony party;
        readonly HashSet<string> answers=new HashSet<string>();
        float until;

        internal PlayerWedding(Ceremony party,float now)
        {
            this.party=party;
            until=now+45;
        }

        internal Vows Reply(string who,string reply,float now)
        {
            var stage=party.stage;
            if(!party.IsPartner(who) || stage==Vows.Married)return stage;
            if(reply=="later")return Vows.End;
            if(stage==Vows.Loading && reply=="arrived")
            {
                if(now>=until)return Vows.End;
                if(answers.Add(who) && answers.Count==2)
                {
                    answers.Clear();
                    until=now+9;
                    return Vows.Welcome;
                }
            }
            if(stage!=Vows.Answer || reply!="yes")return stage;
            if(now>=until)return Vows.End;
            if(!answers.Add(who) || answers.Count<2)return stage;
            until=now+7;
            return Vows.Married;
        }

        internal Vows Tick(float now)
        {
            if(now<until)return party.stage;
            switch(party.stage)
            {
                case Vows.Welcome:
                    until=now+7;
                    return Vows.Question;
                case Vows.Question:
                    if(party.dates.Count>0)
                    {
                        until=now+Ceremony.speakTime;
                        return Vows.Interruption;
                    }
                    goto case Vows.Interruption;
                case Vows.Interruption:
                    if(party.interrupter!=null && now<party.jumped+Ceremony.walkoutTime)return party.stage;
                    until=now+90;
                    return Vows.Answer;
                default: return Vows.End;
            }
        }

        internal string Line(Vows stage)
        {
            switch(stage)
            {
                case Vows.Welcome: return "Welcome to the wedding of "+party.couple+"!";
                case Vows.Question: return party.couple+", will you love and care for each other in sickness and in health, in sorrow and in joy, from this day forward?";
                case Vows.Married: return "I now pronounce you wedded! Congratulations, "+party.couple+"!";
                default: return party.line;
            }
        }
    }
}
