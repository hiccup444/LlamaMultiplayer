using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace LlamaCoop
{
    // Energy, daily counters and the like, when the host sends back an older version of someone's own row.
    static class PersonalEdits
    {
        internal static string Changes(int row,string before,string after)
        {
            var old=JObject.Parse(before);
            var edits=new JObject();
            foreach(var field in JObject.Parse(after).Properties())
                if(!JToken.DeepEquals(old[field.Name],field.Value))edits[field.Name]=new JArray(old[field.Name],field.Value);
            return edits.Count==0?null:Native.Compact(edits);
        }

        internal static string Apply(int row,string snapshot,string changes)
        {
            var data=JObject.Parse(snapshot);
            foreach(var edit in JObject.Parse(changes).Properties())
                data[edit.Name]=Combine(edit.Name,data[edit.Name],edit.Value[0],edit.Value[1]);
            return Native.Compact(data);
        }

        // Numbers that count something. The rest are ids, dates and choices.
        static bool Counts(string field) => field.StartsWith("daily",StringComparison.Ordinal) || field.StartsWith("total",StringComparison.Ordinal) ||
            field=="reputation" || field=="earnedMoney" || field=="energy" || field=="initialValue" || field=="RunTimeValue";

        static bool Number(JToken x) => x?.Type==JTokenType.Integer || x?.Type==JTokenType.Float;

        static JToken Combine(string field,JToken theirs,JToken before,JToken now)
        {
            if(theirs==null || JToken.DeepEquals(theirs,before))return now;
            if(Number(theirs) && Number(before) && Number(now))
            {
                if(field=="jumpRopeScore")return Math.Max((long)theirs,(long)now); // their best
                if(!Counts(field))return now;
                if(theirs.Type==JTokenType.Integer && before.Type==JTokenType.Integer && now.Type==JTokenType.Integer)
                    return (long)theirs+(long)now-(long)before;
                double sum=(double)theirs+(double)now-(double)before;
                return field=="energy"?Math.Min(Math.Max(sum,0),1):sum;
            }
            if(theirs is JArray list && before is JArray had && now is JArray has && had.Count<=has.Count &&
                had.SequenceEqual(has.Take(had.Count),JToken.EqualityComparer))
                return new JArray(list.Concat(has.Skip(had.Count)));
            return now;
        }
    }
}
