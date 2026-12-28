using HarmonyLib;
using Pathfinding;
using UnityEngine;
using UnityEngine.SceneManagement;
using WishUponALlama.Localization;

namespace LlamaCoop
{
    // One more block of MainScene, past the eastern edge of town.
    static partial class Street
    {
        static readonly Vector2[] steps={
            new Vector2(240,304),new Vector2(560,288),new Vector2(976,288),new Vector2(1280,304),
            new Vector2(336,992),new Vector2(768,992),new Vector2(1216,992)
        };
        static readonly Rect bounds=new Rect(260,-40,96,78);
        internal static Vector2 Point(float x,float y)=>new Vector2(bounds.xMin+x/16,bounds.yMax-y/16);
        internal static bool Contains(Vector2 p)=>bounds.Contains(p);
        internal static Vector2 Door(int slot)
        {
            if(slot==0)return CurLocation.MainSceneHouseDoor;
            var step=steps[slot-1];
            return Point(step.x,step.y+16);
        }
        internal static Vector2 Mail(int slot)=>Door(slot)+new Vector2(1.95f,-.45f);
        internal static readonly Vector2 FarmTurn=new Vector2(36.75f,.35f),WaterTurn=new Vector2(55,-40.6f);
        internal static readonly Vector2 FarmEntry=Point(768,1152),WaterEntry=Point(1440,384);
        static readonly Vector2 farmSign=FarmTurn+Vector2.up*1.45f,waterSign=WaterTurn+Vector2.up*1.45f;

        // The town map ends before the street. Mark the turn instead.
        [HarmonyPatch(typeof(CurLocation),"GetPosition")]
        static class StreetPin
        {
            static void Prefix(ref Vector2 pos)
            {
                if(Plugin.Current?.homes!=null && Contains(pos))pos=FarmTurn;
            }
        }

        // Solid pieces can go on the lawns. Keep the two streets and every front walk connected.
        internal static bool Buildable(Vector2 p,bool solid)
        {
            float x=(p.x-bounds.xMin)*16,y=(bounds.yMax-p.y)*16;
            if(x<86 || x>1450 || y<90 || y>1184)return false;
            if(solid && OnRoad(x,y))return false;
            if(Mathf.Abs(x-768)<60 && y>1070 || Mathf.Abs(y-384)<50 && x>1360)return !solid;
            for(int i=0;i<steps.Length;i++)
            {
                var step=steps[i];
                if(x>step.x-offsets[i] && x<step.x-offsets[i]+widths[i] && y>=step.y-100 && y<=step.y)return false;
                if(solid && y>=step.y && y<=step.y+64 && Mathf.Abs(x-step.x)<56)return false;
            }
            return true;
        }

        static bool OnRoad(float x,float y)
        {
            if(Mathf.Abs(y-384)<24 && x>=120 || Mathf.Abs(y-1088)<24 && x>=120 && x<1416)return true;
            if(y>=384 && y<=1088 && (Mathf.Abs(x-144)<24 || Mathf.Abs(x-1392)<24 ||
                Mathf.Abs(x-480)<24 || Mathf.Abs(x-1056)<24))return true;
            if(y>=1088 && Mathf.Abs(x-768)<32 || x>=1392 && Mathf.Abs(y-384)<32)return true;
            if(Mathf.Abs(y-560)<24 && x>=480 && x<=1056)return true;
            if(Mathf.Abs(x-976)<24 && y>=505 && y<=560)return true; // Leave room to sit down.
            foreach(var step in steps)
                if(Mathf.Abs(x-step.x)<16 && y>=step.y && y<=(step.y<500?384:1088))return true;
            return false;
        }

        static GameObject root;
        static readonly InteractableEntity[] doors=new InteractableEntity[Homes.Count];
        static readonly string[] names=new string[Homes.Count];
        static CameraMovement camera;
        static SpriteRenderer lookout;
        static Locale locale;
        static readonly System.Collections.Generic.List<InteractableEntity> signs=new System.Collections.Generic.List<InteractableEntity>();
        static bool onGreen;
        static float nextSigns;
        internal static bool Ready=>root && root.activeInHierarchy;

        internal static void Tick(Session s)
        {
            if(!s.hero || !s.running || s.hero.gameObject.scene.name!="MainScene")return;
            if(!root)
            {
                root=new GameObject("The Green");
                SceneManager.MoveGameObjectToScene(root,s.hero.gameObject.scene);
                locale=Loc.CurrentLocale;
                Build(s);
                Physics2D.SyncTransforms();
                Paths();
                s.CheckRoad(grid);
                nextSigns=0;
            }
            Vector2 here=s.hero.transform.position;
            seasons.Change(s.native.Clock.season);
            bool inside=Contains(here);
            if(inside!=onGreen)Look(inside);
            if(locale!=Loc.CurrentLocale)
            {
                locale=Loc.CurrentLocale;
                foreach(var sign in signs)Label(sign,sign.name);
                for(int i=0;i<doors.Length;i++)Label(doors[i],Homes.Sign(i+1));
            }
            if(!inside)return;
            if(s.Now>=nextSigns)
            {
                nextSigns=s.Now+.5f;
                for(int i=0;i<doors.Length;i++)
                {
                    var resident=Homes.Name(i+1);
                    if(names[i]==resident)continue;
                    names[i]=resident;
                    Label(doors[i],Homes.Sign(i+1));
                }
            }
            if(here.y<-37.4f && Mathf.Abs(here.x-FarmEntry.x)<2)Cross(s,FarmTurn);
            else if(here.x>353.4f && Mathf.Abs(here.y-WaterEntry.y)<2)Cross(s,WaterTurn);
        }

        static void Label(InteractableEntity entry,string name)
        {
            if(!entry)return;
            entry.targetNameOverride=Language.Say(name);
            if(entry.playerIsInFocusWithThisEntity && entry.interactionManager)
                entry.SyncWithInteractionManager();
        }

        // These points are shared game assets. Only the offsets belong to this walk.
        internal static CharacterPath Leg(VectorPoints at,Vector2 from,Vector2 to,int minutes)
        {
            return new CharacterPath{scene="MainScene",src=at,dest=at,startBeyondSrcBy=from-at.value,
                goBeyondDestBy=to-at.value,estimatedMinutesTaken=minutes,speechText=System.Array.Empty<string>()};
        }

        internal static Vector2 Waypoint(Vector2 from,Vector2 to)
        {
            bool here=Contains(from);
            if(here==Contains(to))return to;
            float farm=Vector2.Distance(from,here?FarmEntry:FarmTurn)+Vector2.Distance(to,here?FarmTurn:FarmEntry);
            float water=Vector2.Distance(from,here?WaterEntry:WaterTurn)+Vector2.Distance(to,here?WaterTurn:WaterEntry);
            if(here)return farm<=water?FarmEntry:WaterEntry;
            return farm<=water?FarmTurn:WaterTurn;
        }

        static void Look(bool inside)
        {
            if(!camera)camera=SceneLookup.One<CameraMovement>();
            if(!camera)return;
            onGreen=inside;
            if(!inside)
            {
                ShowLookout();
                camera.SnapPositionToTarget();
                return;
            }
            // The lookout panorama travels with the camera.
            foreach(var r in camera.GetComponentsInChildren<SpriteRenderer>(true))
                if(r.name=="LookOutBackground" && !r.forceRenderingOff)
                {
                    lookout=r;
                    r.forceRenderingOff=true;
                    break;
                }
            var lens=camera.GetComponent<Camera>();
            float h=lens?lens.orthographicSize:8;
            var edge=new Vector2(Mathf.Min(45,lens?h*lens.aspect:14),Mathf.Min(35,h))+.5f*Vector2.one;
            camera.minPosition=bounds.min+edge;
            camera.maxPosition=bounds.max-edge;
            camera.SnapToTargetNow();
        }

        static readonly System.Action<PlayerMovement> cancelWalk=AccessTools.MethodDelegate<System.Action<PlayerMovement>>(
            AccessTools.Method(typeof(PlayerMovement),"CancelClickWalk"));
        internal static void Cross(Session s,Vector2 to)
        {
            if(s!=Plugin.Current || !s.FreeToMove() || s.area!="MainScene" || !s.hero.canMove ||
                s.hero.currentState==PlayerState.sit || s.hero.blockAllActions)return;
            cancelWalk(s.hero);
            s.hero.MovePlayer(to);
            s.hero.Halt();
            s.BringWalkers(to);
            Physics2D.SyncTransforms();
            Look(Contains(to));
        }

        static void ShowLookout()
        {
            if(lookout)lookout.forceRenderingOff=false;
            lookout=null;
        }

        internal static void Clear()
        {
            ShowLookout();
            seasons=null;
            onGreen=false;
            camera=null;
            if(root){root.SetActive(false);Object.Destroy(root);}
            root=null;
            foreach(var part in made)if(part)Object.Destroy(part);
            made.Clear();
            signs.Clear();
            if(grid!=null && AstarPath.active && grid.active==AstarPath.active)AstarPath.active.data.RemoveGraph(grid);
            grid=null;
            System.Array.Clear(doors,0,doors.Length);
            System.Array.Clear(names,0,names.Length);
        }

        // Don't rescan the rest of town just to add the street.
        static GridGraph grid;
        static void Paths()
        {
            var astar=AstarPath.active;
            if(!astar)return;
            grid=(GridGraph)astar.data.AddGraph(typeof(GridGraph));
            grid.name="The Green";
            grid.rotation=new Vector3(-90,0,0);
            grid.center=bounds.center;
            grid.SetDimensions(192,156,.5f);
            grid.collision.use2D=true;
            grid.collision.mask=(1<<13)|(1<<21);
            grid.collision.heightCheck=false;
            grid.collision.diameter=1.3f;
            astar.Scan(grid);
        }

        [HarmonyPatch(typeof(Seeker),"StartPathInternal")]
        static class Walk
        {
            static void Prefix(Pathfinding.Path __0)
            {
                // The click-to-walk seeker normally only looks at the town graph.
                if(grid!=null && __0 is ABPath path && Contains(path.originalStartPoint))
                    path.nnConstraint.graphMask=GraphMask.FromGraph(grid);
            }
        }
    }

    internal sealed partial class Session
    {
        internal void BringWalkers(Vector2 to)
        {
            if(Townsfolk)
                foreach(var obj in Townsfolk.characterGameObjectDictionary.Values)
                    if(obj && obj.activeInHierarchy && obj.TryGetComponent(out Children child) && child.info.m.follow)
                        WalkToTown.Cross(child,to);

            CheckLeads(true);
            foreach(int id in walking)
            {
                var animal=local.Actor(id);
                if(!animal || animal==hero.riddenAnimal || !animal.animalTrait.follow)continue;
                if(animal.aiPath && animal.aiPath.isActiveAndEnabled)animal.aiPath.Teleport(to);
                else animal.transform.position=to;
                animal.animalTrait.location=animal.animalTrait.target=to;
            }
        }
    }
}
