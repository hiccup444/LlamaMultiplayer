using System;
using System.Collections.Generic;
using UnityEngine;

namespace LlamaCoop
{
    internal struct View
    {
        internal float x,y,w,h;

        internal static View Here(Vector2 player)
        {
            var cam=Camera.main;
            if(!cam || !cam.orthographic)return new View{x=player.x,y=player.y,w=14,h=8};
            var center=cam.transform.position;
            return new View{x=center.x,y=center.y,w=cam.orthographicSize*cam.aspect,h=cam.orthographicSize};
        }

        internal bool Contains(Vector2 p,float margin) =>
            Mathf.Abs(p.x-x)<=w+margin && Mathf.Abs(p.y-y)<=h+margin;
    }

    internal sealed class AnimalMotion
    {
        // id, two offsets from the camera and one byte for the pose
        internal const int stride=9,limit=88;
        const int units=32;
        readonly byte[] buffer=new byte[limit*stride];
        readonly Dictionary<int,Sample> sent=new Dictionary<int,Sample>();
        readonly HashSet<int> requested=new HashSet<int>();
        int cursor;

        internal struct Sample
        {
            internal int id;
            internal Vector2 pos,pace;
            internal float time;
            internal byte pose;
            internal bool repeat;
            internal Sample(int id,Vector2 pos,byte pose=0){this.id=id;this.pos=pos;this.pose=pose;time=0;repeat=false;pace=Vector2.zero;}
        }

        internal static float Tolerance(int visible) => Mathf.Lerp(.045f,.38f,Mathf.InverseLerp(15,250,visible));

        internal byte[] Frame(List<Sample> animals,View screen,float now,int[] nearby=null)
        {
            if(nearby!=null)
                foreach(int id in nearby)
                    if(requested.Count<limit)requested.Add(id);
            int visible=0;
            for(int i=0;i<animals.Count;i++)if(screen.Contains(animals[i].pos,0))visible++;
            float tolerance=Tolerance(visible);
            int used=0;
            for(int i=0;i<animals.Count && used<buffer.Length;i++)
            {
                if(cursor>=animals.Count)cursor=0;
                var a=animals[cursor++];
                bool check=requested.Remove(a.id);
                bool known=sent.TryGetValue(a.id,out var previous);
                if(!check && !screen.Contains(a.pos,8) && !(known && screen.Contains(previous.pos,8)))continue;
                if(!screen.Contains(a.pos,900))continue;
                float step=(a.pos-new Vector2(screen.x,screen.y)).sqrMagnitude<9 ? .045f : tolerance;
                float refresh=(a.pose&4)!=0 ? .2f : 1.25f;
                float since=now-previous.time;
                bool walking=(a.pose&previous.pose&4)!=0;
                // The other game keeps the last speed until the stop arrives.
                var guess=walking?previous.pos+previous.pace*since:previous.pos;
                if(!check && known && !previous.repeat && previous.pose==a.pose && since<refresh &&
                    (a.pos-guess).sqrMagnitude<step*step)continue;
                var moved=a.pos-previous.pos;
                if(known && since>.001f && since<=AnimalTrail.longest && moved.sqrMagnitude<=AnimalTrail.jump*AnimalTrail.jump)
                    a.pace=AnimalTrail.Pace(previous.pace,moved/since,walking);
                // send starts and stops twice in case we lose one
                a.repeat=known && ((previous.pose^a.pose)&4)!=0;
                a.time=now;
                sent[a.id]=a;
                Put(buffer,used,a.id);
                Put(buffer,used+2,a.id>>16);
                Put(buffer,used+4,Mathf.RoundToInt((a.pos.x-screen.x)*units));
                Put(buffer,used+6,Mathf.RoundToInt((a.pos.y-screen.y)*units));
                buffer[used+8]=a.pose;
                used+=stride;
            }
            if(used==0)return null;
            var bytes=new byte[used];
            Buffer.BlockCopy(buffer,0,bytes,0,used);
            return bytes;
        }

        internal static void Put(byte[] bytes,int offset,int value)
        {
            bytes[offset]=(byte)value;
            bytes[offset+1]=(byte)(value>>8);
        }

        internal static Sample Decode(byte[] bytes,int offset,float x,float y)
        {
            return new Sample(BitConverter.ToInt32(bytes,offset),
                new Vector2(x+BitConverter.ToInt16(bytes,offset+4)/(float)units,
                    y+BitConverter.ToInt16(bytes,offset+6)/(float)units),bytes[offset+8]);
        }

        internal static Vector2 Step(Vector2 from,Vector2 to,View screen,float dt)
        {
            if(!screen.Contains(from,1.5f))
            {
                if(!screen.Contains(to,1.5f))return to;
                from.x=Mathf.Clamp(from.x,screen.x-screen.w-1.5f,screen.x+screen.w+1.5f);
                from.y=Mathf.Clamp(from.y,screen.y-screen.h-1.5f,screen.y+screen.h+1.5f);
            }
            float speed=(from-to).sqrMagnitude>2.25f ? 7f : 4.5f;
            return Vector2.MoveTowards(from,to,Mathf.Min(speed*dt,.18f));
        }
    }

    internal sealed partial class LocalArea
    {
        sealed class Target
        {
            internal GenericAnimal animal;
            internal bool walking,mounted;
            internal string leader;
            internal bool following => leader!=null;
            Rigidbody2D body;
            bool restoreBody;

            internal Target(GenericAnimal a)
            {
                animal=a;
                walking=a.aiPath && a.aiPath.canMove;
                body=a.myRigidbody?a.myRigidbody:a.GetComponent<Rigidbody2D>();
                // A fence on the guest can push a correction back every physics tick.
                restoreBody=body && body.bodyType==RigidbodyType2D.Dynamic;
                if(restoreBody)body.bodyType=RigidbodyType2D.Kinematic;
            }
            internal byte pose;
            internal float received;
            internal long sequence;
            internal AnimalTrail trail;
            internal int shown=-1;
            internal void Draw(Vector2 movement,float dt)
            {
                bool moving=!trail.settling && movement.sqrMagnitude>.04f*dt*dt;
                int next=pose;
                if(moving)next=AnimalPose.Walk(animal.anim,movement);
                if(next==shown && (int)animal.currentState==(next&3))return;
                AnimalPose.Apply(animal,(byte)next,moving?movement:Vector2.zero);
                shown=next;
            }

            internal void Release()
            {
                if(restoreBody && body && body.bodyType==RigidbodyType2D.Kinematic)body.bodyType=RigidbodyType2D.Dynamic;
                if(!animal)return;
                if(animal.isActiveAndEnabled && animal.currentState==AnimalStates.rest && !animal.ridden)
                    animal.StartCoroutine(animal.SleepTimer());
                if(!animal.aiPath)return;
                var path=animal.aiPath;
                if(path.isActiveAndEnabled && !animal.ridden)path.Teleport(animal.transform.position);
                path.canMove=walking;
            }
        }

        readonly List<AnimalMotion.Sample> positions=new List<AnimalMotion.Sample>();
        readonly Dictionary<int,Target> targets=new Dictionary<int,Target>();
        readonly List<int> expired=new List<int>();
        float checkAt;
        readonly List<int> missing=new List<int>(16);

        // A local wander can bring an animal on screen while it's still across the farm.
        internal int[] Missing(View screen,float now)
        {
            if(now<checkAt)return null;
            checkAt=now+.22f;
            missing.Clear();
            foreach(var pair in animals)
            {
                if(targets.TryGetValue(pair.Key,out var target) && now-target.received<((target.pose&4)!=0 ? .85f : 1.9f))continue;
                if(!pair.Value || !pair.Value.isActiveAndEnabled || !screen.Contains(pair.Value.transform.position,7))continue;
                missing.Add(pair.Key);
                if(missing.Count==16)break;
            }
            return missing.Count==0 ? null : missing.ToArray();
        }

        internal List<AnimalMotion.Sample> Positions()
        {
            positions.Clear();
            foreach(var pair in animals)
            {
                var a=pair.Value;
                if(!a || Plugin.Current?.Leader(pair.Key)!=null)continue;
                positions.Add(new AnimalMotion.Sample(pair.Key,a.transform.position,a.isActiveAndEnabled?AnimalPose.Read(a):(byte)0));
            }
            return positions;
        }

        internal void ReleaseAnimals()
        {
            foreach(var target in targets.Values)target.Release();
            targets.Clear();
        }

        internal void ReleaseAnimal(int id)
        {
            if(!targets.TryGetValue(id,out var t))return;
            t.Release();
            targets.Remove(id);
        }

        internal GenericAnimal Actor(int id) => animals.TryGetValue(id,out var actor)?actor:null;

        internal void Read(Parcel frame,float now,string farmer=null)
        {
            for(int i=0;i<frame.tracks.Length;i+=AnimalMotion.stride)
            {
                var point=AnimalMotion.Decode(frame.tracks,i,frame.x,frame.y);
                if(!animals.TryGetValue(point.id,out var a) || !a || a.ridden || a.animalTrait.follow ||
                    Plugin.Current?.Leader(point.id)!=farmer)continue;
                targets.TryGetValue(point.id,out var target);
                // Each walker has their own clock.
                bool sameWalker=target!=null && target.animal==a && target.leader==farmer;
                if(sameWalker && frame.seq<=target.sequence)continue;
                if(!a.gameObject.activeSelf)
                {
                    a.transform.position=point.pos;
                    a.gameObject.SetActive(true);
                }
                if(!sameWalker)
                {
                    target?.Release();
                    targets[point.id]=target=new Target(a){leader=farmer};
                }
                if(a.aiPath)a.aiPath.canMove=false;
                target.sequence=frame.seq;
                target.received=now;
                target.mounted=target.following && frame.mount==point.id;
                target.trail.Add(point.pos,frame.time,now,(point.pose&4)!=0,target.following);
                target.pose=point.pose;
            }
        }

        internal bool Driven(GenericAnimal a) => a.animalTrait!=null && !a.ridden &&
            targets.TryGetValue(a.animalTrait.id,out var target) && target.animal==a;

        internal void Align(View screen,float now)
        {
            expired.Clear();
            float dt=Time.unscaledDeltaTime;
            foreach(var pair in targets)
            {
                var target=pair.Value;
                var a=target.animal;
                if(!a || !a.isActiveAndEnabled || a.ridden || now-target.received>=4)
                {
                    target.Release();
                    expired.Add(pair.Key);
                    continue;
                }
                if(target.mounted)continue; // Rider moves both of them.
                var t=a.transform;
                var from=t.position;
                var next=target.trail.Next(from,screen,now,dt,target.following);
                var move=next-(Vector2)from;
                if(move.sqrMagnitude>0)t.position=new Vector3(next.x,next.y,from.z);
                target.Draw(move,dt);
            }
            foreach(int id in expired)targets.Remove(id);
        }
    }
}
