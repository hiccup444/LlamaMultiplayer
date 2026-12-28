using System;
using System.Collections.Generic;
using System.Linq;

namespace LlamaCoop
{
    internal sealed partial class Native
    {
        // Positions in the game's list of save objects.
        internal const int clock=0, health=1, bag=2, position=3, herd=4, money=5, player=6, shopAnimals=7, shopBreeds=8, townPets=9,
            pastAnimals=10, shopBuildings=11, mailbox=12, requests=13, breeds=14, jobs=15, acceptedJobs=16, wildAnimals=17,
            decor=18, buildings=19, fixtures=20, tiles=21, settings=22, ponds=23, movies=24, flags=25, bodyParts=26,
            animalAward=56, breedAward=57, butterflies=58, flowers=59, food=60, friendshipAward=61, fruits=62, mushrooms=63, shells=64, starfish=65,
            journal=80, items=81, feed=82, water=83, cutGrass=84, grass=85, paths=86, outside=91, interiors=92, trees=93,
            chestView=94, awards=95, boxes=96, chests=97, gems=98, boarded=99;
    }

    internal enum Owner { Host, Everyone, Player }

    // Turns two versions of a row into a list of edits, then applies those edits to someone else's version.
    internal sealed class Merge
    {
        internal readonly Func<int,string,string,string> changes,apply;
        internal Merge(Func<int,string,string,string> changes,Func<int,string,string,string> apply)
        {
            this.changes=changes;
            this.apply=apply;
        }
    }

    internal sealed class SaveRow
    {
        internal readonly Owner owner;
        internal bool local; // stays on this PC
        internal Merge merge; // without one, the first person to change the row wins
        internal Merge meanwhile; // keeps what a guest did to their own row while the host was answering
        internal string conflict;
        internal Action<Native,object,string> load; // without one, the saved fields are copied over
        internal Action<Session,object> refresh;
        internal SaveRow(Owner owner) {this.owner=owner;}
    }

    // Townsfolk and children aren't listed. Native sorts those by type.
    internal static class Rows
    {
        internal const string spotTaken="Someone else changed that spot.";
        const string binChanged="That bin already changed.";

        static readonly SaveRow hostOnly=new SaveRow(Owner.Host);
        static readonly Merge entries=new Merge(EntryEdits.Changes,EntryEdits.Apply);
        static readonly Merge map=new Merge(MapEdits.Changes,MapEdits.Apply);
        static readonly Merge layout=new Merge(LayoutEdits.Changes,LayoutEdits.Apply);
        static readonly Merge personal=new Merge(PersonalEdits.Changes,PersonalEdits.Apply);
        static readonly Merge quests=new Merge(QuestEdits.Changes,QuestEdits.Apply);

        static readonly Dictionary<int,SaveRow> all=new Dictionary<int,SaveRow>
        {
            {Native.clock,new SaveRow(Owner.Host)},
            {Native.chestView,new SaveRow(Owner.Host)},

            {Native.health,new SaveRow(Owner.Player){meanwhile=personal}},
            {Native.bag,new SaveRow(Owner.Player){meanwhile=new Merge(BagEdits.Changes,BagEdits.Apply)}},
            {Native.position,new SaveRow(Owner.Player)},
            {Native.player,new SaveRow(Owner.Player){meanwhile=personal}},
            {Native.settings,new SaveRow(Owner.Player){local=true}},
            {Native.mailbox,new SaveRow(Owner.Player){meanwhile=new Merge(Letters.Changes,Letters.Merge),load=(n,state,json)=>n.letters.Apply((Mailbox)state,json,n.Clock.days),
                refresh=(s,o)=>Session.ShowMailFlag()}},
            {Native.movies,new SaveRow(Owner.Player){meanwhile=personal}},
            {Native.bodyParts,new SaveRow(Owner.Player)},
            {Native.journal,new SaveRow(Owner.Player){meanwhile=personal}},
            {Native.outside,new SaveRow(Owner.Player)},
            {Native.interiors,new SaveRow(Owner.Player)},
            {Native.awards,new SaveRow(Owner.Player){meanwhile=personal}},

            {Native.money,new SaveRow(Owner.Everyone){merge=new Merge(WalletEdits.Changes,WalletEdits.Apply),
                conflict="The farm can't afford that.",refresh=(s,o)=>s.RefreshMoney()}},
            {Native.shopAnimals,new SaveRow(Owner.Everyone){merge=entries,conflict="Someone else already bought that animal."}},
            {Native.shopBreeds,new SaveRow(Owner.Everyone){merge=entries,conflict="Someone else already bought that animal."}},
            {Native.townPets,new SaveRow(Owner.Everyone){merge=entries,conflict="That animal already changed."}},
            {Native.pastAnimals,new SaveRow(Owner.Everyone){merge=entries,conflict="That animal already changed."}},
            {Native.shopBuildings,new SaveRow(Owner.Everyone){conflict="The building shop changed. Check it again."}},
            {Native.breeds,new SaveRow(Owner.Everyone){merge=new Merge(BreedEdits.Changes,BreedEdits.Apply),conflict="Someone else just registered a breed. Check the list again.",
                load=(n,state,json)=>BreedEdits.Load((AnimalBreed)state,json)}},
            {Native.acceptedJobs,new SaveRow(Owner.Everyone){conflict="Someone else just took a job. Check the board again."}},
            {Native.boarded,new SaveRow(Owner.Everyone){merge=entries,conflict="That animal already changed."}},

            {Native.herd,new SaveRow(Owner.Everyone){merge=entries,conflict="That animal already changed.",
                refresh=(s,o)=>Herd.Refresh((Animals)o,s.area)}},
            {Native.wildAnimals,new SaveRow(Owner.Everyone){merge=entries,conflict="Someone else already took care of that animal.",
                refresh=(s,o)=>{s.strays?.Notice();Herd.Refresh((Animals)o,s.area);}}},
            {Native.items,new SaveRow(Owner.Everyone){merge=entries,conflict="Someone else already changed that item.",
                refresh=(s,o)=>Fruit.Refresh()}},
            {Native.boxes,new SaveRow(Owner.Everyone){merge=entries,conflict="That planter already changed.",
                refresh=(s,o)=>Session.RefreshPlanters()}},
            {Native.chests,new SaveRow(Owner.Everyone){merge=entries,conflict="Someone else used that chest. Check it again.",
                refresh=(s,o)=>Chests.Refresh((StorageContents)o)}},
            {Native.feed,Bin()},
            {Native.water,Bin()},

            {Native.requests,new SaveRow(Owner.Everyone){merge=quests,conflict="That adoption request has changed.",
                load=(n,state,json)=>RequestBoard.Apply((AdoptionRequests)state,json),
                refresh=(s,o)=>s.redrawJobs=s.redrawRequests=true}},
            {Native.jobs,new SaveRow(Owner.Everyone){merge=quests,conflict="That job changed. Check the board again.",
                load=(n,state,json)=>QuestBoard.Apply((Quests)state,json),
                refresh=(s,o)=>s.redrawJobs=true}},
            {Native.flags,new SaveRow(Owner.Everyone){merge=quests,conflict="Someone else updated that part of the story.",
                load=(n,state,json)=>StoryObjects.Apply((ObjectRetrievalStatuses)state,json)}},

            {Native.buildings,new SaveRow(Owner.Everyone){merge=map,conflict="Someone else built there or changed that building.",
                load=(n,state,json)=>Buildings.Apply((PlacedBuildings.Mutable)state,json,(SceneInfo)n.game.objects[Native.outside])}},
            {Native.trees,new SaveRow(Owner.Everyone){merge=map,conflict=spotTaken,
                load=(n,state,json)=>Vegetation.Apply((TreeState)state,json)}},
            {Native.grass,new SaveRow(Owner.Everyone){merge=map,conflict=spotTaken,
                load=(n,state,json)=>TerrainSync.Grass((VectorList)state,json,true)}},
            {Native.cutGrass,new SaveRow(Owner.Everyone){merge=map,conflict=spotTaken,
                load=(n,state,json)=>TerrainSync.Grass((VectorList)state,json,false)}},

            {Native.ponds,new SaveRow(Owner.Everyone){merge=layout,conflict=spotTaken,
                load=(n,state,json)=>Ponds.Apply((PlacedPonds)state,json)}},
            {Native.paths,new SaveRow(Owner.Everyone){merge=layout,conflict=spotTaken,
                load=(n,state,json)=>TerrainSync.Paths((PlacedItems)state,json,n.Bag)}},
            {Native.tiles,new SaveRow(Owner.Everyone){merge=layout,conflict=spotTaken,
                load=(n,state,json)=>FloorTiles.Apply((PlacedItems)state,json,n.Bag)}},
            {Native.decor,new SaveRow(Owner.Everyone){merge=layout,conflict=spotTaken,
                load=(n,state,json)=>Placed.Apply((PlacedItems)state,json,n.Bag,false)}},
            {Native.fixtures,new SaveRow(Owner.Everyone){merge=layout,conflict=spotTaken,
                load=(n,state,json)=>Placed.Apply((PlacedItems)state,json,n.Bag,true)}},

            {Native.animalAward,Exhibit(Owner.Everyone)},
            {Native.breedAward,Exhibit(Owner.Everyone)},
            {Native.butterflies,Exhibit(Owner.Everyone)},
            {Native.flowers,Exhibit(Owner.Everyone)},
            {Native.friendshipAward,Exhibit(Owner.Everyone)},
            {Native.food,Exhibit(Owner.Everyone)},
            {Native.fruits,Exhibit(Owner.Everyone)},
            {Native.mushrooms,Exhibit(Owner.Everyone)},
            {Native.shells,Exhibit(Owner.Everyone)},
            {Native.starfish,Exhibit(Owner.Everyone)},
            {Native.gems,Exhibit(Owner.Everyone)}
        };

        static SaveRow Exhibit(Owner owner) =>
            new SaveRow(owner){conflict="Someone else just changed that exhibit.",refresh=(s,o)=>Museum.Refresh((MuseumPaintingSO)o)};

        static SaveRow Bin() => new SaveRow(Owner.Everyone){merge=entries,conflict=binChanged,
            refresh=(s,o)=>BarnBins.Refresh((BinStatuses)o)};

        // Pieces that come out of a bag. Ponds have names instead.
        internal static bool Layout(int row) => Of(row).merge==layout && row!=Native.ponds;
        internal static bool Listed(int row) => all.ContainsKey(row);
        internal static SaveRow Of(int row) => all.TryGetValue(row,out var rules)?rules:hostOnly;

        internal static IEnumerable<int> For(Owner owner) => all.Where(r=>r.Value.owner==owner).Select(r=>r.Key);
    }
}
