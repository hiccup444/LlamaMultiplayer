using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Check the whole batch before touching the farm or the live scene.
    internal struct FarmChanges
    {
        const float maxBalance = 10_000_000_000f;
        const int fewAnimals = 64; // past this, sending the whole herd is simpler
        readonly Session session;
        readonly Native native;
        readonly Farm farm;
        readonly string who;
        readonly bool own;
        readonly Farmer farmer;
        readonly Parcel request;
        Dictionary<int, string> merged;
        HashSet<int> matched;
        Farmer romance;

        internal FarmChanges(Session session, string who, Parcel change)
        {
            this = default;
            this.session = session;
            native = session.native;
            farm = session.farm;
            this.who = who;
            own = who == session.Me;
            farmer = farm.players[who];
            request = change;
        }

        string Check()
        {
            string failed = null;
            if (request.rows.TryGetValue(Native.player, out var json))
            {
                romance = new Farmer();
                romance.Romance(json);
                if (!farm.CanChange(who, romance))
                    failed = farm.Committed(who) ? "You're already engaged or married." :
                        "Someone else is already engaged to that character.";
            }
            foreach (var pair in request.rows)
            {
                int row = pair.Key;
                if (row < 1 || row >= native.game.objects.Count || pair.Value == null) throw new FormatException();
                if (native.personal.Contains(row) || native.npc.Contains(row)) continue;
                var rules = Rows.Of(row);
                if (!own && rules.merge != null)
                {
                    if (merged == null) merged = new Dictionary<int, string>();
                    string live = native.Capture(row);
                    string combined = rules.merge.apply(row, live, pair.Value);
                    if (combined == null) failed = rules.conflict;
                    // On the first day, a fruit that was just picked looks the same as one nobody touched.
                    else if (row == Native.items && native.Clock.days == 0 && request.rows.ContainsKey(Native.bag) &&
                        EntryEdits.MadeTwice(row, live, pair.Value)) failed = rules.conflict;
                    else merged[row] = combined;
                    continue;
                }
                if (!own && (rules.owner != Owner.Everyone || !request.previous.TryGetValue(row, out var rev) ||
                    rev != farm.Revision(row)))
                {
                    if (request.rows.Count == 1 && row != Native.money && farm.shared.TryGetValue(row, out var live) && live == pair.Value)
                    {
                        if (matched == null) matched = new HashSet<int>();
                        matched.Add(row);
                        continue;
                    }
                    session.plugin.Trace($"Conflict on {native.game.objects[row].name} ({row}), revision {farm.Revision(row)}");
                    failed = rules.conflict ?? "Someone else changed that first.";
                }
                if (row == Native.money)
                {
                    float balance = Balance(pair.Value);
                    if (float.IsNaN(balance) || balance < 0 || balance > maxBalance) failed = "Check the shared balance.";
                }
            }
            if (failed != null || own) return failed;
            return CheckShared();
        }

        string CheckShared()
        {
            bool moving = request.rows.TryGetValue(Native.herd, out var herd);
            bool building = request.rows.TryGetValue(Native.buildings, out var plans);
            request.rows.TryGetValue(Native.flags, out var story);
            if ((moving || building || story != null) && BarnSpace.Renamed(native, herd, plans, story))
                return "That barn just changed. Try again.";
            if (moving)
            {
                bool changed = !request.previous.TryGetValue(Native.herd, out var known) || known != farm.Revision(Native.herd);
                if (BarnSpace.Taken(native, herd, changed)) return "Someone else filled the last space.";
                if (request.rows.ContainsKey(Native.boarded) && SharedCare.Forgets(HerdRecords.Read(native.Capture(Native.herd)), herd))
                    return Rows.Of(Native.boarded).conflict;
            }
            if (Finds.Taken((ObjectRetrievalStatuses)native.game.objects[Native.flags], request.finds))
                return "Someone else already found that.";
            if (PaidTwice()) return "Someone else already did that.";
            string busy = session.chestAccess.InUse(who, request.rows);
            if (busy != null) return busy;
            if (Clash(Native.grass, Native.cutGrass) || Clash(Native.cutGrass, Native.grass))
                return Rows.spotTaken;
            return null;
        }

        // The balance moved since they paid, and what they paid for is already done.
        bool PaidTwice()
        {
            if (merged == null || !merged.ContainsKey(Native.money)) return false;
            if ((double?)JObject.Parse(request.rows[Native.money])["amount"] < 0 && request.rows.TryGetValue(Native.herd, out var care) &&
                (!request.previous.TryGetValue(Native.herd, out var herd) || herd != farm.Revision(Native.herd)) &&
                SharedCare.Overheals(HerdRecords.Read(native.Capture(Native.herd)), care)) return true;
            if (request.previous.TryGetValue(Native.money, out var seen) && seen == farm.Revision(Native.money)) return false;
            if (request.rows.TryGetValue(Native.flags, out var flags) &&
                QuestEdits.AnyDone(Native.flags, native.Capture(Native.flags), flags)) return true;
            foreach (var row in merged)
            {
                if (row.Key == Native.money || row.Key == Native.breeds || row.Key == Native.flags) continue;
                string live = native.Capture(row.Key);
                if (Rows.Of(row.Key).merge.changes(row.Key, live, row.Value) != null) continue;
                if (row.Key != Native.items || !EntryEdits.MadeTwice(row.Key, live, request.rows[row.Key])) return true;
            }
            return false;
        }

        // A refused purchase shouldn't undo a conversation.
        bool Keeps(int row) => !own && (romance == null || farmer.SameRomance(romance)) &&
            (native.npc.Contains(row) && !Gifted(row) || row == Native.position || row == Native.mailbox || row == Native.journal);

        string Kept()
        {
            if (own) return "";
            if (request.rows.TryGetValue(Native.money, out var edit) && (double?)JObject.Parse(edit)["amount"] < 0)
                return " No money was spent.";
            if (!request.rows.TryGetValue(Native.bag, out var now)) return "";
            var bag = BagEdits.Changes(Native.bag, farmer.personal[Native.bag], now);
            if (bag == null) return "";
            var items = (JObject)JObject.Parse(bag)["items"];
            bool used = items.Properties().Any(p => (int)p.Value["count"] < 0);
            return used ? " You still have your items." : "";
        }

        // They get the present back, so it can't count.
        bool Gifted(int row) => request.rows.ContainsKey(Native.bag) &&
            Presents(request.rows[row]) != (farmer.relationships.TryGetValue(row, out var before) ? Presents(before) : 0);

        internal static int Presents(string json) => (int?)JObject.Parse(json)["presentsDaily"] ?? 0;

        static float Balance(string wallet) => (float)JObject.Parse(wallet)["initialValue"];

        bool Clash(int row, int other) => request.rows.TryGetValue(row, out var edits) &&
            MapEdits.Clash(edits, merged.TryGetValue(other, out var json) ? json : native.Capture(other));

        void Refuse(Parcel answer)
        {
            if (request.family.HasValue) answer.family = farmer.family ?? new FamilyDays(farmer.lastVisit);
            foreach (var row in request.rows)
            {
                int id = row.Key;
                if (!Keeps(id))
                {
                    answer.rows[id] = farm.Row(farmer, id);
                    answer.previous[id] = farm.Revision(id);
                    continue;
                }
                if (native.npc.Contains(id))
                {
                    farmer.relationships[id] = Native.Split(row.Value, true);
                    continue;
                }
                // They read the letter, but the attachment didn't make it into the bag.
                string kept = row.Value;
                if (id == Native.mailbox && request.rows.ContainsKey(Native.bag))
                    kept = native.letters.Unclaimed(farmer.personal[id], kept);
                farmer.personal[id] = kept;
                if (kept == row.Value) continue;
                answer.rows[id] = kept;
                answer.previous[id] = farm.Revision(id);
            }
        }

        void UpdateAdoptions(Parcel answer, Parcel broadcast)
        {
            if (romance == null || !request.rows.ContainsKey(Native.herd) || !request.rows.TryGetValue(Native.townPets, out var pets))
                return;
            if (merged != null && merged.TryGetValue(Native.townPets, out var all)) pets = all;
            var progress = farm.adoptions.Add(farm.shared[Native.townPets], pets, native.Clock.days, who);
            if (progress == farm.adoptions) return;
            farm.adoptions = answer.adoptions = broadcast.adoptions = progress;
            farmer.adoptedDay = progress.day;
            farmer.adopted = progress.By(who, progress.day);
            if (!own) session.ShowAdoptions(progress);
            session.GoalsChanged();
        }

        void ReplyWithChanges(int row, string value, Parcel answer)
        {
            bool known = request.previous.TryGetValue(row, out var seen);
            if (known && seen == farm.Revision(row)) return;
            if (!known || !Herd.Tracks(row) || !farm.OnlyEdits(row, seen))
            {
                answer.rows[row] = value;
                return;
            }
            // They already have the rest of the herd.
            var edits = HerdRecords.Read(value).Settle(request.rows[row]);
            if (row == Native.herd) answer.animalEdits = edits;
            else answer.strayEdits = edits;
        }

        void RefreshHost(Parcel broadcast)
        {
            if (request.key == "ferry" && Ferry.GoesTo(request.area) && request.rows.ContainsKey(Native.money)) Ferry.Arrive(farmer, request);
            // Spawning a new animal can change the shop and wallet. Finish the sale first.
            foreach (int row in broadcast.previous.Keys) native.Apply(row, farm.shared[row]);
            foreach (int row in broadcast.previous.Keys) session.RefreshWorld(row);
        }

        internal string Apply(Parcel answer, Parcel broadcast)
        {
            if (!own && request.nurseryVersion < farmer.nurseryVersion) farmer.KeepBaby(request.rows);
            string failed = Check();
            if (failed != null)
            {
                Refuse(answer);
                return failed + Kept();
            }

            if (!own && request.rows.ContainsKey(Native.wildAnimals) && request.rows.ContainsKey(Native.herd))
                TameRewards.Check(native, request.rows, merged, answer);
            UpdateAdoptions(answer, broadcast);
            farmer.lastVisit = request.count;
            if (request.family.HasValue) farmer.family = request.family;
            if (request.rows.ContainsKey(Native.awards)) session.awardsChanged = true;
            string item = null, kind = null;
            int count = 0;
            if (request.rows.ContainsKey(Native.money)) Session.Reason(request.rows, farmer.personal[Native.bag], out item, out count, out kind);
            foreach (var pair in request.rows)
            {
                int row = pair.Key;
                if (matched != null && matched.Contains(row))
                {
                    answer.rows[row] = farm.shared[row];
                    answer.previous[row] = farm.Revision(row);
                    continue;
                }
                string value = pair.Value;
                if (native.game.objects[row] is ChildrenInfo) value = session.ChildRow(farmer, row, value, answer);
                if (own) native.last[row] = value;
                if (native.personal.Contains(row))
                {
                    farmer.personal[row] = value;
                    continue;
                }
                if (merged != null && merged.TryGetValue(row, out var combined))
                {
                    value = combined;
                    ReplyWithChanges(row, value, answer);
                }
                if (native.npc.Contains(row))
                {
                    farmer.relationships[row] = Native.Split(value, true);
                    if (!own) continue;
                    value = Native.Split(value, false);
                    if (value == farm.shared[row]) continue;
                }
                var changes = Herd.Tracks(row) && session.people.Count > (own ? 1 : 2) ?
                    HerdRecords.Read(farm.shared[row]).ChangesTo(HerdRecords.Read(value), fewAnimals) : null;
                if (changes != null)
                {
                    if (changes.Count == 0 && own)
                    {
                        // Keep the latest positions for saves and late joins.
                        farm.shared[row] = value;
                        continue;
                    }
                    if (changes.Count > 0)
                    {
                        if (row == Native.herd) broadcast.animalEdits = Native.Compact(changes);
                        else broadcast.strayEdits = Native.Compact(changes);
                    }
                }
                if (row == Native.buildings) Buildings.MoveExits(farm, value);
                if (row == Native.money) session.Record(who, Balance(farm.shared[row]), Balance(value), item, count, kind);
                farm.Set(row, value, changes != null || Herd.Tracks(row) && !own && session.people.Count == 2);
                if (own && row == Native.townPets) native.Adoptions();
                if (!native.npc.Contains(row) && changes == null) broadcast.rows[row] = value;
                answer.previous[row] = broadcast.previous[row] = farm.Revision(row);
            }
            if (!own) RefreshHost(broadcast);
            if (romance != null && farmer.UpdateRomance(romance)) session.Roster();
            if (farmer.namingParent == who && request.rows.ContainsKey(farmer.nursery)) session.ShareName(who, farmer);
            if (request.family.HasValue) session.FamilyChanged();
            return null;
        }
    }
}
