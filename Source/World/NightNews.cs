using System.Collections.Generic;
using System.Linq;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // The host's game says what happened overnight in a few popups. Guests get the same in one note.
    internal sealed partial class Session
    {
        const int mostRunaways=3; // more than this won't fit in the note
        readonly HashSet<int> lostBefore=new HashSet<int>();

        IEnumerable<Animal> Runaways() => ((Animals)native.game.objects[Native.pastAnimals]).animalDict.Values
            .Where(animal=>animal!=null && animal.status==AnimalStatus.RANAWAY);

        void RememberRunaways()
        {
            lostBefore.Clear();
            lostBefore.UnionWith(Runaways().Select(animal=>animal.id));
        }

        void ShowNightNews(string spouse)
        {
            var news=new List<string>();
            if(spouse!=null)news.Add(Loc.Format("ui.spouse_chores",spouse.Replace("*","")));
            news.AddRange(Runaways().Where(animal=>!lostBefore.Contains(animal.id)).Take(mostRunaways)
                .Select(animal=>Loc.Format("ui.animal_ran_away",animal.animalName,Loc.AnimalType(animal.type))));
            var weak=TimeController.WeakAnimalsNotice((Animals)native.game.objects[Native.herd]);
            if(weak!=null)news.Add(weak);
            if(news.Count!=0)plugin.Note(string.Join("\n",news));
        }
    }
}
