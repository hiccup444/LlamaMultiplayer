using System;
using System.Collections.Generic;
using System.Reflection;

namespace LlamaCoop
{
    // Runs on the host when a player asks for something: void Method(string who,Parcel m)
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class FromGuestAttribute : Attribute
    {
        internal readonly string op;
        internal readonly bool limited;
        internal FromGuestAttribute(string op,bool limited=true)
        {
            this.op=op;
            this.limited=limited;
        }
    }

    // Runs on a guest when the host sends something: void Method(Parcel m)
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class FromHostAttribute : Attribute
    {
        internal readonly string op;
        internal readonly bool needsFarm; // wait until the farm finishes loading
        internal FromHostAttribute(string op,bool needsFarm=false)
        {
            this.op=op;
            this.needsFarm=needsFarm;
        }
    }

    internal sealed class Messages
    {
        internal readonly Dictionary<string,Action<string,Parcel>> requests=new Dictionary<string,Action<string,Parcel>>();
        internal readonly Dictionary<string,Action<Parcel>> updates=new Dictionary<string,Action<Parcel>>();
        internal readonly HashSet<string> unlimited=new HashSet<string>();
        internal readonly HashSet<string> needFarm=new HashSet<string>();

        internal Messages(params object[] features)
        {
            const BindingFlags methods=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            foreach(var feature in features)
                foreach(var method in feature.GetType().GetMethods(methods))
                {
                    var request=method.GetCustomAttribute<FromGuestAttribute>();
                    if(request!=null)
                    {
                        requests.Add(request.op,(Action<string,Parcel>)Delegate.CreateDelegate(typeof(Action<string,Parcel>),feature,method));
                        if(!request.limited)unlimited.Add(request.op);
                    }
                    var update=method.GetCustomAttribute<FromHostAttribute>();
                    if(update!=null)
                    {
                        updates.Add(update.op,(Action<Parcel>)Delegate.CreateDelegate(typeof(Action<Parcel>),feature,method));
                        if(update.needsFarm)needFarm.Add(update.op);
                    }
                }
        }
    }
}
