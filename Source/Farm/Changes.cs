using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    internal sealed partial class Session
    {
        const int scanSlices = 12;
        int slice;
        readonly Dictionary<int, string> held = new Dictionary<int, string>();
        readonly HashSet<int> dirty = new HashSet<int>();
        internal readonly Finds finds = new Finds();
        internal void Touch(int row) => dirty.Add(row);
        internal void RefreshWorld(int row)
        {
            var refresh = Rows.Of(row).refresh;
            if (refresh == null) return;
            // a failed refresh shouldn't stop the change reaching the other players
            try { refresh(this, native.game.objects[row]); }
            catch (Exception e) { plugin.Warn("Couldn't refresh " + row, e); }
        }
        internal bool Unconfirmed(int row) => pending && sent.ContainsKey(row);

        float lastBalance;
        internal bool BagReady()
        {
            if (pending) return false;
            if (native.last[Native.bag] != native.Capture(Native.bag)) Scan(true);
            return !pending;
        }

        // A guest changing their own bag or position rarely needs a farm scan.
        void FlushBefore(Parcel m)
        {
            if (m.op == "change" && m.rows != null)
            {
                foreach (int i in m.rows.Keys)
                {
                    if (i != Native.player && (native.personal.Contains(i) || native.npc.Contains(i))) continue;
                    if (Herd.Tracks(i) || !native.last.TryGetValue(i, out var old) || old != native.Capture(i))
                    {
                        Scan(true);
                        return;
                    }
                }
                return;
            }
            Scan(true);
        }

        static Parcel WithRows(string action) => new Parcel {
            op = action,
            rows = new Dictionary<int, string>(),
            previous = new Dictionary<int, long>()
        };

        internal void Scan(bool all)
        {
            if (!running || pending || !Hosting && startingDay) return;
            if (Hosting) Ponds.Rehome(this);
            string bag = null, player = null;
            if (hero)
            {
                if (!all)
                {
                    bag = Cooking.Bag(native);
                    player = native.Capture(Native.player);
                    all = hero.playerMoney.initialValue != lastBalance || native.last[Native.bag] != bag || native.last[Native.player] != player;
                }
                lastBalance = hero.playerMoney.initialValue;
                if (all || slice == 0 || arrived && !SceneTransition.transitionInProgress)
                {
                    native.Locate(hero, area);
                    player = null; // Locate may have changed the return scene.
                    dirty.Add(Native.position);
                    if (arrived && !SceneTransition.transitionInProgress)
                    {
                        dirty.Add(Native.outside);
                        dirty.Add(Native.herd);
                        arrived = false;
                    }
                }
            }
            var packet = WithRows("change");
            packet.count = native.Clock.days;
            slice = (slice + 1) % scanSlices;
            foreach (int i in native.scanOrder)
            {
                if (!all && i != Native.player && i != Native.bag && i != Native.money && i != Native.items &&
                    !dirty.Contains(i) && i % scanSlices != slice) continue;
                var rules = Rows.Of(i);
                if (rules.local || !Hosting && rules.owner == Owner.Host && !native.personal.Contains(i) && !native.npc.Contains(i)) continue;
                string json = i == Native.bag ? bag : i == Native.player ? player : null;
                if (json == null) json = i == Native.bag ? Cooking.Bag(native) : native.Capture(i);
                if (i == Native.jobs) CheckPins();
                if (i == Native.requests) CheckRequestPins();
                if (native.last.TryGetValue(i, out var old) && old == json) continue;
                if (native.npc.Contains(i))
                {
                    if (Native.Split(old, true) == Native.Split(json, true)) { native.last[i] = json; continue; }
                    if (!Hosting) json = Native.Split(json, true);
                }
                // Town pets age on the host.
                if (!Hosting && i == Native.townPets && HerdRecords.Read(old).Ids.SequenceEqual(HerdRecords.Read(json).Ids))
                {
                    native.last[i] = json;
                    continue;
                }
                if (!Hosting && rules.merge != null)
                {
                    var edits = rules.merge.changes(i, old, json);
                    if (edits == null) { native.last[i] = json; continue; }
                    json = edits;
                }
                packet.rows[i] = json;
                packet.previous[i] = versions.TryGetValue(i, out long v) ? v : 0;
            }
            dirty.Clear();
            if (familyChanged) packet.family = family;
            if (packet.rows.Count != 0 || packet.family.HasValue)
            {
                familyChanged = false;
                if (collecting) packet.key = jobId;
                packet.finds = finds.Take();
                Action(packet);
            }
        }

        internal void Action(Parcel m)
        {
            if (pending) return;
            m.token = token;
            if (m.op == "change") m.nurseryVersion = nurseryVersion;
            m.seq = ++sequence;
            if (Hosting) { Commit(Me, m); return; }
            pending = true;
            requestTime = Now;
            sent.Clear();
            // the bag is always sent in full
            if (m.rows != null)
                foreach (var row in m.rows)
                    sent[row.Key] = row.Key == Native.bag ? row.Value : native.Capture(row.Key);
            Send(link.Owner, m);
            orders.TakeOut(m);
        }

        void Commit(string who, Parcel request)
        {
            var answer = WithRows("answer");
            answer.seq = request.seq;
            var patch = WithRows("patch");
            switch (request.op)
            {
                case "change" when request.rows != null && request.previous != null:
                    answer.name = new FarmChanges(this, who, request).Apply(answer, patch);
                    break;
                case "buy":
                case "plant":
                case "harvest":
                    answer.name = Fulfil(who, request, farm.players[who], answer, patch);
                    break;
                case "drop":
                case "pickup":
                    answer.name = ItemTransfer.Apply(this, who, request, answer, patch);
                    break;
                case "gather":
                    answer.name = forage.Give(who, request, answer);
                    break;
                default:
                    throw new FormatException("Unknown action");
            }
            if (patch.rows.Count > 0 || patch.loot != null || patch.animalEdits != null || patch.strayEdits != null)
                Broadcast(patch, who);
            if (who == Me) Apply(answer);
            else Send(who, answer);
            if (hero) lastBalance = hero.playerMoney.initialValue;
        }

        readonly Queue<Parcel> late = new Queue<Parcel>(); // changes that have to wait for our next answer

        // We've spent or earned something the host hasn't heard about.
        bool Unpaid()
        {
            if (Hosting) return false;
            if (!pending || !sent.TryGetValue(Native.money, out var known)) known = native.last[Native.money];
            return known != native.Capture(Native.money);
        }

        bool CanKeep(Parcel m)
        {
            foreach (var row in m.rows)
            {
                if (pending && sent.ContainsKey(row.Key)) continue;
                string before = native.last[row.Key], now = native.Capture(row.Key);
                if (before == now) continue;
                var rules = Rows.Of(row.Key);
                var merge = rules.merge ?? rules.meanwhile;
                if (merge == null)
                {
                    if (m.name != null || rules.owner != Owner.Player) return false;
                    continue;
                }
                var extra = merge.changes(row.Key, before, now);
                if (extra == null) continue;
                string combined = merge.apply(row.Key, row.Value, extra);
                if (combined == null) return false;
                // Someone else already did what we paid for.
                if (row.Key != Native.money && rules.merge != null && (combined == row.Value ||
                    row.Key == Native.flags && QuestEdits.AnyDone(row.Key, row.Value, extra))) return false;
            }
            return true;
        }

        bool Fits(Parcel m)
        {
            foreach (var row in m.rows)
                if (!Fits(row.Key, row.Value)) return false;
            return (m.animalEdits == null || Fits(Native.herd, m.animalEdits, animals: true)) &&
                (m.strayEdits == null || Fits(Native.wildAnimals, m.strayEdits, animals: true));
        }

        bool Fits(int row, string theirs, bool animals = false)
        {
            var merge = Rows.Of(row).merge;
            if (merge == null || sent.ContainsKey(row)) return true;
            string before = native.last[row], now = native.Capture(row);
            if (before == now) return true;
            var extra = merge.changes(row, before, now);
            if (extra == null) return true;
            if (animals) return Accepted(row, theirs).With(JObject.Parse(extra)) != null;
            return merge.apply(row, theirs, extra) != null;
        }

        HerdRecords Accepted(int row, string edits) =>
            HerdRecords.Read(held.TryGetValue(row, out var prior) ? prior : native.last[row]).Accept(JObject.Parse(edits));

        // Until the host answers, there's no telling what our own changes were based on.
        bool Waits(Parcel m) => pending && (Unpaid() || !Fits(m));

        // Refunding a purchase shouldn't undo a conversation or mark a letter unread.
        void Undo(Parcel m)
        {
            string opened = native.Capture(Native.mailbox);
            string unclaimed = native.letters.Unclaimed(native.last[Native.mailbox], opened);
            if (opened != unclaimed) native.Apply(Native.mailbox, unclaimed);
            bool returningItems = native.last[Native.bag] != native.Capture(Native.bag);
            foreach (int i in native.scanOrder)
            {
                var rules = Rows.Of(i);
                if (rules.local) continue;
                if (rules.owner == Owner.Host)
                {
                    // If we put the present back in the bag, it can't count for friendship.
                    if (!returningItems || !native.npc.Contains(i)) continue;
                    var person = (CharacterInfo)native.game.objects[i];
                    if (person.m.presentsDaily == 0 || person.m.presentsDaily <= FarmChanges.Presents(native.last[i])) continue;
                }
                if (i == Native.position || i == Native.mailbox || i == Native.journal) continue;
                if (m.rows.ContainsKey(i) || Unconfirmed(i) || native.last[i] == native.Capture(i)) continue;
                ApplyRow(i, native.last[i], undo: true);
            }
            finds.Forget();
            plugin.Note("That changed while you were working on it. Check it again.");
        }

        [FromHost("answer", needsFarm: true)]
        void Answer(Parcel m)
        {
            if (m.seq != sequence) return;
            Apply(m);
            FareAnswer(m);
            // send the purchase and its cost together
            if (Unpaid()) Scan(true);
            CatchUp();
        }

        void AcceptAnimals(Parcel m, int row, string edits)
        {
            if (edits != null) m.rows[row] = Accepted(row, edits).ToString();
        }

        // apply the earlier herd changes before our own
        void SettleAnimals(Parcel m, int row, string edits)
        {
            if (edits == null) return;
            var herd = HerdRecords.Read(held.TryGetValue(row, out var prior) ? prior : native.last[row]);
            foreach (var old in late)
            {
                if (old.rows.TryGetValue(row, out var all)) herd = HerdRecords.Read(all);
                string more = row == Native.herd ? old.animalEdits : old.strayEdits;
                if (more != null) herd = herd.Accept(JObject.Parse(more));
            }
            m.rows[row] = herd.Accept(JObject.Parse(edits)).ToString();
        }

        [FromHost("patch", needsFarm: true)]
        void Patch(Parcel m)
        {
            if (late.Count > 0 || Waits(m)) { late.Enqueue(m); return; }
            Apply(m);
        }

        void CatchUp()
        {
            while (late.Count > 0 && !Waits(late.Peek()))
            {
                var update = late.Dequeue();
                // The answer may already include this.
                foreach (var row in update.previous)
                {
                    if (!versions.TryGetValue(row.Key, out var known) || known < row.Value) continue;
                    update.rows.Remove(row.Key);
                    if (row.Key == Native.herd) update.animalEdits = null;
                    if (row.Key == Native.wildAnimals) update.strayEdits = null;
                }
                Apply(update);
            }
        }

        void Apply(Parcel reply)
        {
            bool answer = reply.op == "answer";
            bool patch = reply.op == "patch";
            if (reply.loot != null) ground.visible = reply.loot;
            if (!Hosting && patch)
            {
                AcceptAnimals(reply, Native.herd, reply.animalEdits);
                AcceptAnimals(reply, Native.wildAnimals, reply.strayEdits);
                if (!pending && reply.rows.Count > 0 && reply.rows.Any(row => native.last[row.Key] != native.Capture(row.Key)))
                    Scan(true);
            }
            if (answer) BeginAnswer(reply);
            foreach (var row in reply.previous)
                if (!versions.TryGetValue(row.Key, out var revision) || revision < row.Value)
                    versions[row.Key] = row.Value;

            bool undo = Unpaid() && !CanKeep(reply);
            if (!undo && answer && !Hosting) undo = !PutPiecesBack(reply);

            bool TakingBack(int row)
            {
                if (reply.rows.ContainsKey(row)) return undo || (answer && reply.name != null);
                return undo && !Unconfirmed(row) && native.last[row] != native.Capture(row);
            }

            // The salon charges for the look. Buying a shirt also unlocks it in the closet.
            bool returnedClothes = TakingBack(Native.bodyParts);
            bool redraw = returnedClothes || TakingBack(Native.player);
            var preview = returnedClothes ? ReturnedClothes.Preview(plugin) : null;
            if (undo) Undo(reply);
            foreach (var row in reply.rows)
            {
                int id = row.Key;
                string value = row.Value;
                if (patch && native.npc.Contains(id))
                    value = Native.Combine(value, Native.Split(native.Capture(id), true));
                if (Unconfirmed(id))
                {
                    held[id] = value;
                    continue;
                }
                if (answer && reply.key == "walk" && native.game.objects[id] is ChildrenInfo child)
                {
                    // don't roll back the child's day when the walk ends
                    child.m.follow = false;
                    native.last[id] = value;
                    visitingKids.Update(visitingKids.list);
                    continue;
                }
                ApplyRow(id, value, undo);
            }

            if (returnedClothes) ReturnedClothes.Check(this);
            if (redraw) ReturnedClothes.Redraw(this, preview);
            if (reply.family.HasValue) RestoreFamily(reply.family.Value);
            if (reply.adoptions != null) ShowAdoptions(reply.adoptions);
            else if (reply.name != null && reply.rows.ContainsKey(Native.player) && adoptions != null) ShowAdoptions(adoptions);
            if (!answer) return;

            bool failed = reply.name != null;
            orders.UpdateCart(reply);
            if (!failed && reply.key == "harvest") forage.CollectHarvest(reply.item);
            orders.Next(failed);
            forage.Answered(reply);
            if (failed)
            {
                CancelReady();
                receipts.Cancel();
            }
        }

        void BeginAnswer(Parcel reply)
        {
            SettleAnimals(reply, Native.herd, reply.animalEdits);
            SettleAnimals(reply, Native.wildAnimals, reply.strayEdits);
            pending = false;
            if (reply.name != null) plugin.Note(reply.name);
            orders.Settle(reply);
            foreach (var row in sent) native.last[row.Key] = row.Value;
            sent.Clear();

            // Anything queued before this answer is older.
            foreach (var old in late)
            {
                if (reply.loot != null) old.loot = null;
                if (reply.adoptions != null) old.adoptions = null;
            }
            foreach (var row in held)
                if (!reply.rows.ContainsKey(row.Key)) reply.rows.Add(row.Key, row.Value);
            held.Clear();
        }

        void ApplyRow(int row, string value, bool undo)
        {
            var heldItem = row == Native.bag ? native.Bag.currentItem : null;
            string combined = Hosting || undo ? null : MergeWhileWaiting(row, value);
            native.Apply(row, value);
            if (combined != null)
            {
                // The next scan should only send what we did while waiting.
                Rewind(row, combined);
            }
            if (row == Native.bag)
            {
                if (combined == null) KeepCooking();
                else orders.checkSpace = true;
                orders.RefreshBag(heldItem);
            }
            if (combined != null) Touch(row);
            RefreshWorld(row);
        }

        string MergeWhileWaiting(int row, string value)
        {
            var rules = Rows.Of(row);
            var merge = rules.merge ?? rules.meanwhile;
            if (merge == null || !native.last.TryGetValue(row, out var before)) return null;
            if (row == Native.bag) Cooking.Check(native, before, value);
            var now = native.Capture(row);
            if (now == before) return null;
            var edits = merge.changes(row, before, now);
            if (edits == null) return null;
            var combined = merge.apply(row, value, edits);
            if (combined == null) plugin.Note("That changed while you were working on it. Check it again.");
            return combined;
        }
    }
}
