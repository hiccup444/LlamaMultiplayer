using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LlamaCoop
{
    // The last herd each guest actually got on arrival, not whatever's on the farm when they leave.
    internal sealed class SentHerds
    {
        readonly List<(string who, string text)> visits = new List<(string, string)>();
        int size;

        // Guests arriving together often share the exact same string.
        int Cost(string text) => visits.Exists(v => ReferenceEquals(v.text, text)) ? 0 : text.Length;

        internal void Prepare(string who, Parcel welcome, Parcel hello)
        {
            string before = null;
            int at = visits.FindIndex(v => v.who == who);
            if (at >= 0)
            {
                before = visits[at].text;
                Forget(at);
            }
            welcome.rows.TryGetValue(Native.herd, out var now);
            Visit.Compare(welcome, hello, before);
            if (now == null || now.Length < HerdUpdate.minHerdChars || now.Length > HerdUpdate.maxHerdChars) return;
            while (visits.Count >= 8 || size + Cost(now) > HerdUpdate.maxHerdChars) Forget(0);
            size += Cost(now);
            visits.Add((who, now));
        }

        void Forget(int at)
        {
            string text = visits[at].text;
            visits.RemoveAt(at);
            size -= Cost(text);
        }
    }

    // Petting one animal shouldn't cost another 500 on rejoining.
    internal sealed class HerdUpdate
    {
        internal const int minHerdChars = 4 * 1024;
        internal const int maxHerdChars = 4 * 1024 * 1024;
        const int maxCuts = 1024;

        public List<int> cuts = new List<int>();
        public List<string> replace = new List<string>();
        public int length;

        // Keep the exact saved text, including positions and the order of the animals.
        internal static HerdUpdate Between(string before, string now)
        {
            if (now.Length < minHerdChars || now.Length > maxHerdChars) return null;
            var changes = new HerdUpdate { length = now.Length };
            int left = 0, right = 0, used = 0, from = 0;
            while (true)
            {
                int oldEnd = before.IndexOf(HerdRecords.nextAnimal, left, StringComparison.Ordinal);
                int nextEnd = now.IndexOf(HerdRecords.nextAnimal, right, StringComparison.Ordinal);
                bool last = oldEnd < 0 || nextEnd < 0;
                if (last) { oldEnd = before.Length; nextEnd = now.Length; }
                if (oldEnd - left != nextEnd - right || string.CompareOrdinal(before, left, now, right, oldEnd - left) != 0)
                {
                    while (left < oldEnd && right < nextEnd && before[left] == now[right]) { left++; right++; }
                    int end = oldEnd, to = nextEnd;
                    while (end > left && to > right && before[end - 1] == now[to - 1]) { end--; to--; }
                    if (left > 0 && char.IsHighSurrogate(before[left - 1])) { left--; right--; }
                    if (end < before.Length && char.IsLowSurrogate(before[end])) { end++; to++; }
                    used += 20 + to - right;
                    if (used > now.Length / 8 || changes.replace.Count >= maxCuts) return null;
                    changes.cuts.Add(left - from);
                    changes.cuts.Add(end - left);
                    changes.replace.Add(now.Substring(right, to - right));
                    from = end;
                }
                if (last) return changes;
                left = oldEnd + 1;
                right = nextEnd + 1;
            }
        }

        internal string Apply(string before)
        {
            if (length < 0 || length > maxHerdChars || replace.Count > maxCuts || cuts.Count != replace.Count * 2)
                throw new InvalidDataException("Bad herd update.");
            var text = new StringBuilder(length);
            int at = 0;
            for (int i = 0; i < replace.Count; i++)
            {
                int keep = cuts[i * 2], skip = cuts[i * 2 + 1];
                if (keep < 0 || keep > before.Length - at || skip < 0 || skip > before.Length - at - keep ||
                    replace[i] == null || keep + replace[i].Length > length - text.Length)
                    throw new InvalidDataException("Bad animal record.");
                text.Append(before, at, keep).Append(replace[i]);
                at += keep + skip;
            }
            if (before.Length - at != length - text.Length) throw new InvalidDataException("Incomplete herd.");
            return text.Append(before, at, before.Length - at).ToString();
        }
    }
}
