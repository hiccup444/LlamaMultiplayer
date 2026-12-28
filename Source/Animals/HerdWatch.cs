using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace LlamaCoop
{
    // Finds the animals that changed since the last look. Writing the whole herd out to compare it is slow.
    internal sealed class HerdWatch
    {
        readonly Dictionary<int,Animal> seen=new Dictionary<int,Animal>();
        readonly Dictionary<int,string> coats=new Dictionary<int,string>();
        readonly Dictionary<int,string> changed=new Dictionary<int,string>();
        readonly List<int> gone=new List<int>();
        readonly List<Type> types=new List<Type>();
        internal Strays strays;
        string run;
        HerdRecords records;
        int maxFollowing;

        // Saves and new arrivals need to know where everyone is standing.
        internal HerdRecords Read(Animals herd,bool positions=false)
        {
            // The same Forest is a different maze after walking into the next one.
            if(records==null || maxFollowing!=herd.maxFollowingAnimals || strays!=null && strays.Run!=run)
            {
                run=strays?.Run;
                records=HerdRecords.Read(Coats.Capture(herd,Still(JsonUtility.ToJson(herd))));
                seen.Clear();
                coats.Clear();
                foreach(var pair in herd.animalDict)
                {
                    seen[pair.Key]=AnimalFields.Copy(pair.Value);
                    if(WardrobeApi.Animals)coats[pair.Key]=Coats.Keys(pair.Value.coloring);
                }
                maxFollowing=herd.maxFollowingAnimals;
                types.Clear();
                types.AddRange(herd.unlockedTypes);
                return records;
            }
            changed.Clear();
            gone.Clear();
            foreach(var pair in herd.animalDict)
            {
                var animal=pair.Value;
                string keys=WardrobeApi.Animals?Coats.Keys(animal.coloring):null;
                if(seen.TryGetValue(pair.Key,out var was) && (!WardrobeApi.Animals || coats[pair.Key]==keys) &&
                    (AnimalFields.Same(was,animal) || !positions && Creeping(was,animal)) &&
                    (!positions || was.location==animal.location && was.target==animal.target))continue;
                seen[pair.Key]=AnimalFields.Copy(animal);
                if(WardrobeApi.Animals)coats[pair.Key]=keys;
                changed[pair.Key]=Coats.Write(HerdRecords.Clean(Still(JsonUtility.ToJson(animal))),keys);
            }
            if(seen.Count!=herd.animalDict.Count)
            {
                foreach(int id in seen.Keys)
                    if(!herd.animalDict.ContainsKey(id))gone.Add(id);
                foreach(int id in gone){seen.Remove(id);coats.Remove(id);}
            }
            if(!SameTypes(herd.unlockedTypes))
            {
                types.Clear();
                types.AddRange(herd.unlockedTypes);
                records=records.WithTypes(types);
            }
            if(changed.Count>0 || gone.Count>0)records=records.With(changed,gone);
            return records;
        }

        // Friendship goes up a little on every step of a walk. Eight people walking animals would send nothing else.
        static bool Creeping(Animal was,Animal animal)
        {
            const float step=.25f;
            float love=was.love;
            if(!animal.follow || Math.Abs(animal.love-love)>=step)return false;
            was.love=animal.love;
            bool same=AnimalFields.Same(was,animal);
            was.love=love;
            return same;
        }

        // How much friendship from walking hasn't been sent yet.
        internal float Unsent(Animal animal) => seen.TryGetValue(animal.id,out var was) && Creeping(was,animal)?animal.love-was.love:0;

        internal void AddUnsent(Animal animal,float love)
        {
            if(love!=0 && seen.TryGetValue(animal.id,out var was))animal.love=was.love+love;
        }

        bool SameTypes(List<Type> now)
        {
            if(types.Count!=now.Count)return false;
            for(int i=0;i<now.Count;i++)
                if(types[i]!=now[i])return false;
            return true;
        }

        // Follow is local. A shared true makes every farmhand the target.
        string Still(string json)
        {
            json=json.Replace("\"follow\":true","\"follow\":false");
            return strays==null?json:strays.Shared(json);
        }
    }

    // Built from the class itself, so a field the game adds later is compared too.
    static class AnimalFields
    {
        const BindingFlags fields=BindingFlags.Instance|BindingFlags.Public;
        static readonly HashSet<string> skipped=new HashSet<string>{"location","target","follow"};
        static readonly MethodInfo clone=typeof(object).GetMethod("MemberwiseClone",BindingFlags.Instance|BindingFlags.NonPublic);
        internal static readonly Func<Animal,Animal,bool> Same=Compare();

        static Func<Animal,Animal,bool> Compare()
        {
            var a=Expression.Parameter(typeof(Animal));
            var b=Expression.Parameter(typeof(Animal));
            return Expression.Lambda<Func<Animal,Animal,bool>>(Fields(typeof(Animal),a,b),a,b).Compile();
        }

        static Expression Fields(System.Type type,Expression a,Expression b)
        {
            Expression all=Expression.Constant(true);
            foreach(var field in type.GetFields(fields))
            {
                if(field.IsNotSerialized || type==typeof(Animal) && skipped.Contains(field.Name) ||
                    typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType))continue;
                all=Expression.AndAlso(all,Equal(field.FieldType,Expression.Field(a,field),Expression.Field(b,field)));
            }
            return all;
        }

        static Expression Equal(System.Type type,Expression a,Expression b)
        {
            if(type.IsPrimitive || type.IsEnum)return Expression.Equal(a,b);
            if(type==typeof(string) || type==typeof(int[]))
                return Expression.Call(typeof(AnimalFields),nameof(SameValue),null,a,b);
            // Anything new counts as changed. It's slower, but nothing gets lost.
            if(!type.IsClass || type.IsArray || type.IsGenericType)return Expression.Constant(false);
            var none=Expression.Constant(null,type);
            var both=Expression.AndAlso(Expression.NotEqual(a,none),Expression.NotEqual(b,none));
            return Expression.OrElse(Expression.ReferenceEqual(a,b),Expression.AndAlso(both,Fields(type,a,b)));
        }

        static bool SameValue(string a,string b) => string.Equals(a,b);

        static bool SameValue(int[] a,int[] b)
        {
            if(a==b)return true;
            if(a==null || b==null || a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)
                if(a[i]!=b[i])return false;
            return true;
        }

        internal static Animal Copy(Animal animal)
        {
            var copy=(Animal)clone.Invoke(animal,null);
            foreach(var field in parts)
            {
                var value=field.GetValue(animal);
                if(value!=null)field.SetValue(copy,clone.Invoke(value,null));
            }
            return copy;
        }

        static readonly FieldInfo[] parts=Array.FindAll(typeof(Animal).GetFields(fields),field=>
            !field.IsNotSerialized && !field.FieldType.IsValueType && field.FieldType!=typeof(string) &&
            !typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType));
    }
}
