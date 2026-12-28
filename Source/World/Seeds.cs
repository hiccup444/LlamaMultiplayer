using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using Random=UnityEngine.Random;

namespace LlamaCoop
{
    static class Seeds
    {
        // String.GetHashCode can change between processes.
        internal static int For(int seed,string key,int index=0)
        {
            unchecked
            {
                uint n=(uint)seed ^ 2166136261u;
                foreach(char c in key)n=(n^c)*16777619;
                n^=(uint)index;
                n=(n^(n>>16))*0x7feb352du;
                n=(n^(n>>15))*0x846ca68bu;
                n^=n>>16;
                return n==0 ? 1 : (int)n;
            }
        }

        internal static WeatherState Weather(int seed,int day)
        {
            if(day<=2)return WeatherState.sun;
            switch((uint)For(seed,"weather",day)%3)
            {
                case 0:return day%80>=60?WeatherState.snow:WeatherState.rain;
                case 1:return WeatherState.cloudy;
                default:return WeatherState.sun;
            }
        }
    }

    [HarmonyPatch(typeof(DateController),"updateWeather")]
    static class Forecast
    {
        static bool Prefix(DateController __instance)
        {
            var s=Plugin.Current;
            if(s==null || !s.running)return true;
            var time=__instance.curtime;
            time.weather=Seeds.Weather(s.worldSeed,time.days);
            var effects=__instance.WeatherController;
            if(effects && effects.activeInHierarchy)effects.GetComponent<WeatherController>().updateWeather();
            return false;
        }
    }

    // The game flips a coin for petals and falling leaves. Everyone on the farm gets the same one.
    [HarmonyPatch(typeof(WeatherController),"updateWeather")]
    static class Leaves
    {
        static void Postfix(WeatherController __instance)
        {
            var s=Plugin.Current;
            var time=__instance.curTime;
            if(s==null || !s.running || time.weather!=WeatherState.sun || GameWideSettings.current?.weatherEffectsEnabled==false)return;
            bool falling=Seeds.For(s.worldSeed,"leaves",time.days)%2==0;
            __instance.springLeaves.SetActive(falling && time.season==0);
            __instance.fallLeaves.SetActive(falling && time.season==2);
        }
    }

    // Forest generation yields between the trees and the geese. Don't leave
    // Unity's random stream pointing at the maze for the rest of the frame.
    [HarmonyPatch]
    static class ForestRolls
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach(string name in new[]{"generateMaze","PlantTrees","ArrivalAnimals","GenerateObjects",
                "PopulateCharPaths","SpawnRandomGeese","PlaceCampfire"})
                yield return AccessTools.Method(typeof(ForestGeneration),name);
        }

        static void Prefix(MethodBase __originalMethod,int ___curSeed,out Random.State? __state)
        {
            __state=null;
            var s=Plugin.Current;
            if(s==null || !s.running)return;
            __state=Random.state;
            Random.InitState(Seeds.For(___curSeed,__originalMethod.Name));
        }
        static void Finalizer(Random.State? __state)
        {
            if(__state.HasValue)Random.state=__state.Value;
        }
    }

    // Two people on a goose chase see each other, so give them the same hedges.
    [HarmonyPatch(typeof(GooseMiniGame),"generateMaze")]
    static class GooseHedges
    {
        static void Prefix(out Random.State? __state)
        {
            __state=null;
            var s=Plugin.Current;
            if(s==null || !s.running)return;
            __state=Random.state;
            Random.InitState(Seeds.For(s.worldSeed,"hedges",s.Today));
        }
        static void Finalizer(Random.State? __state)
        {
            if(__state.HasValue)Random.state=__state.Value;
        }
    }
}
