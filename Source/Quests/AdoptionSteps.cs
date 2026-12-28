using System;
using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        // What the game hands out at the end of each milestone scene. The first task is the next milestone.
        static readonly (int goal,string[] tasks)[] milestones=
        {
            (5,new[]{"Adopt15","UnlockLlama","UnlockHorse","UnlockPig","UnlockGeese"}),
            (15,new[]{"Adopt25","UnlockCow","UnlockHedgehog"}),
            (25,new[]{"Adopt50","UnlockAxolotl","UnlockFrog"}),
            (50,new[]{"Adopt100","UnlockCapybara","UnlockGuineaPig","UnlockFish"}),
            (100,new[]{"Adopt200","UnlockDeer","UnlockSheep"}),
            (200,new string[0])
        };
        const int firstUpgrade=50, secondUpgrade=200; // adoptions

        // The scene is missed if someone disconnects during it, or two adoptions at once skip the exact number.
        // The game adds Adopt200 by itself on load, so having the next milestone doesn't mean the scene finished.
        bool MissedStep(ObjectRetrievalStatuses flags,out List<string> done,out List<string> next)
        {
            done=new List<string>();
            next=new List<string>();
            if(!Hosting || adoptions==null)return false;
            int total=adoptions.total;
            var known=((Animals)native.game.objects[Native.herd]).unlockedTypes;
            foreach(var step in milestones)
            {
                if(step.goal>total)break;
                var task=Jobs.curQuests.FirstOrDefault(q=>q!=null && q.id=="Adopt"+step.goal);
                if(task==null)continue;
                if(!task.completed)done.Add(task.id);
                next.AddRange(step.tasks.Where(id=>!Jobs.curQuests.Any(q=>q!=null && q.id==id) && !known.Contains(Species(id))));
            }
            return done.Count+next.Count>0 || total>=firstUpgrade && flags.GetStatus("adoptionUpgrade1Available") ||
                total>=secondUpgrade && flags.GetStatus("adoptionUpgrade2Available");
        }

        static Type Species(string task)
        {
            if(task=="UnlockGeese")return Type.Goose;
            return Enum.TryParse(task.Replace("Unlock",""),out Type type)?type:Type.Any;
        }

        void FinishStep(QuestController quests,ObjectRetrievalStatuses flags,List<string> done,List<string> next)
        {
            foreach(var id in done)quests.CompleteQuest(id);
            foreach(var id in next)quests.AddQuestFromDictionary(id);
            if(adoptions.total>=firstUpgrade)flags.SetStatus("adoptionUpgrade1Available");
            if(adoptions.total>=secondUpgrade)flags.SetStatus("adoptionUpgrade2Available");
            Touch(Native.flags);
        }
    }
}
