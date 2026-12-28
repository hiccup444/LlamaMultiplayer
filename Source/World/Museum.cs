using System.Linq;
using UnityEngine;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const float donationTime=3; // seconds. The person who gave the last item gets there first
        float checkMuseum;

        internal void ExhibitChanged()
        {
            if(running)checkMuseum=Now+donationTime;
        }

        // Two people can fill the last two exhibits at once, and each still sees the other's as empty.
        void CheckMuseum()
        {
            if(checkMuseum==0 || Now<checkMuseum || pending || paused || SceneTransition.transitionInProgress)return;
            checkMuseum=0;
            if(simulation!=Me || Jobs.curQuests.Any(q=>q!=null && q.id=="MuseumComplete" && q.redeemed))return;
            foreach(var group in Object.FindObjectsByType<MuseumGroup>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(group.museumGroupSO.paintings.All(p=>p.fulfilled))group.CheckCompleted();
        }
    }

    static class Museum
    {
        // CheckCompleted would pay this farmer for someone else's donation.
        internal static void Refresh(MuseumPaintingSO exhibit)
        {
            if(SceneTransition.transitionInProgress)return;
            if(exhibit.fulfilled)Plugin.Current?.ExhibitChanged();
            // The museum is switched off while we are in another room of the building.
            foreach(var painting in UnityEngine.Object.FindObjectsByType<MuseumPainting>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(painting.museumSO==exhibit)painting.UpdateCheck(exhibit.fulfilled);
            foreach(var group in UnityEngine.Object.FindObjectsByType<MuseumGroup>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(group.check && group.museumGroupSO.paintings.Contains(exhibit))
                    group.check.sprite=group.museumGroupSO.paintings.All(p=>p.fulfilled)?group.checkMark:group.x;
        }
    }
}
