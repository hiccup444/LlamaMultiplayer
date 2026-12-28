using UnityEngine;
using UnityEngine.Rendering;

namespace LlamaCoop
{
    internal sealed class Rider
    {
        internal readonly GenericAnimal horse;
        readonly Animator body;
        readonly AnimatorOverrideController riding;
        readonly SortingGroup animal,bottoms;
        readonly int horseOrder,bottomsOrder;
        readonly Transform root,together,pasture;
        readonly Vector3 standing;
        readonly SpriteRenderer seat,strap;
        readonly Transform water;
        static Sprite[] frames;
        float offset;
        int lastPose=-1;

        static int Number(Sprite sprite)
        {
            var name=sprite.name;
            int.TryParse(name.Substring(name.LastIndexOf('_')+1),out var index);
            return index;
        }

        static Sprite[] Load(string name)
        {
            var sprites=Resources.LoadAll<Sprite>("Animations/HorseRiding/"+name);
            System.Array.Sort(sprites,(a,b)=>Number(a).CompareTo(Number(b)));
            return sprites;
        }

        static SpriteRenderer Saddle(Transform parent,string name,int order,SpriteRenderer material)
        {
            var part=new GameObject(name).AddComponent<SpriteRenderer>();
            part.transform.SetParent(parent,false);
            part.sharedMaterial=material.sharedMaterial;
            part.sortingLayerID=parent.GetComponent<SpriteRenderer>().sortingLayerID;
            part.sortingOrder=order;
            return part;
        }

        internal Rider(GenericAnimal mount,Transform puppet,Animator farmer,PlayerGearSocket pants)
        {
            horse=mount;
            body=farmer;
            water=horse.transform.Find("Water");
            root=puppet;
            standing=body.transform.localPosition;
            animal=horse.GetComponent<SortingGroup>();
            if(animal)
            {
                // PlayerMovement.SetRide does this too. A bush is in front of both of them or behind both.
                horseOrder=animal.sortingOrder;
                pasture=horse.transform.parent;
                together=new GameObject("Riding").transform;
                together.SetParent(root,false);
                var group=together.gameObject.AddComponent<SortingGroup>();
                group.sortingLayerID=animal.sortingLayerID;
                body.transform.SetParent(together,true);
                horse.transform.SetParent(together,true);
            }

            riding=new AnimatorOverrideController(body.runtimeAnimatorController);
            foreach(var dir in new[]{"Up","Left","Right"})
            {
                var clip=Resources.Load<AnimationClip>("Animations/HorseRiding/rideSit"+dir);
                if(clip)riding["sit"+dir]=clip;
            }
            body.runtimeAnimatorController=riding;
            if(frames==null || frames.Length==0 || !frames[0])
            {
                frames=Load("PlayerSaddle");
                var updated=Load("UpdatedSaddle");
                if(frames.Length>=12 && updated.Length>=6)System.Array.Copy(updated,3,frames,3,3);
            }
            var gear=horse.GetComponentInChildren<GearSocket>(true);
            if(horse.saddleIdleDown?.Length>0)
                strap=Saddle(horse.transform,"Visiting saddle",9,(gear?gear.transform:horse.transform).GetComponent<SpriteRenderer>());
            if(frames.Length<12)return;
            seat=Saddle(body.transform,"PlayerSaddle",2,(pants?pants.transform:body.transform).GetComponent<SpriteRenderer>());
            if(pants && pants.bodyPartManager.GetBottoms(pants.player.appearance.bottomsName)?.aboveSaddle==true)
            {
                bottoms=pants.GetComponent<SortingGroup>();
                bottomsOrder=bottoms.sortingOrder;
                bottoms.sortingOrder=seat.sortingOrder+1;
            }
        }

        // The player can still be facing the last cardinal direction on a diagonal.
        internal static Direction Facing(GenericAnimal mount,Direction fallback)
        {
            if(!mount.anim)return fallback;
            var facing=new Vector2(mount.anim.GetFloat("X"),mount.anim.GetFloat("Y"));
            if(facing==Vector2.zero)return fallback;
            var dir=DirectionExtension.ToDirectionVector(facing);
            if(dir.x!=0)return dir.x>0?Direction.Right:Direction.Left;
            return dir.y>0?Direction.Up:Direction.Down;
        }

        internal void Draw(Vector2 dir,FarmerWalk.Step frame)
        {
            // A horse outruns the herd. Keep it on the same step as its rider.
            var anim=horse.anim;
            int pose=AnimalPose.Walk(anim,dir);
            if(!frame.walking)pose&=~4;
            if(pose!=lastPose && anim && anim.isActiveAndEnabled)
            {
                AnimalPose.Apply(horse,(byte)pose,Vector2.zero);
                lastPose=pose;
            }
            offset=Mathf.MoveTowards(offset,dir.x*.2f,8*Time.unscaledDeltaTime);
            float lift=dir.y<0?.65f:dir.y>0?.9f:.77f;
            var ground=new Vector3(frame.feet.x+offset,frame.feet.y,0);
            root.position=new Vector3(frame.feet.x,frame.feet.y+lift,0);
            if(together)
            {
                together.position=ground;
                body.transform.position=root.position+standing;
                animal.sortingOrder=dir.y<0?horseOrder+3:horseOrder-1;
            }
            horse.transform.position=ground;
            if(water && water.gameObject.activeSelf!=frame.wet)water.gameObject.SetActive(frame.wet);
            if(seat)
            {
                int first=dir.y<0?0:dir.y>0?3:dir.x>0?6:9;
                float t=body.GetCurrentAnimatorStateInfo(0).normalizedTime%1;
                seat.sprite=frames[first+(t<.4918f?0:t<.6557f?1:2)];
            }
            if(strap && anim)
            {
                strap.enabled=dir.y<0;
                if(strap.enabled)
                {
                    var sprites=anim.GetBool("Follow") && horse.saddleWalkDown?.Length>0?horse.saddleWalkDown:horse.saddleIdleDown;
                    float t=Mathf.Repeat(anim.GetCurrentAnimatorStateInfo(0).normalizedTime,1);
                    strap.sprite=sprites[Mathf.FloorToInt(t*sprites.Length)%sprites.Length];
                }
            }
        }

        internal void Remove()
        {
            if(body)body.runtimeAnimatorController=riding.runtimeAnimatorController;
            Object.Destroy(riding);
            if(seat)Object.Destroy(seat.gameObject);
            if(strap)Object.Destroy(strap.gameObject);
            if(water && !horse.ridden)water.gameObject.SetActive(false);
            if(bottoms)bottoms.sortingOrder=bottomsOrder;
            if(!together)return;
            if(horse && horse.transform.parent==together)
            {
                horse.transform.SetParent(pasture,true);
                animal.sortingOrder=horseOrder;
            }
            if(body)
            {
                body.transform.SetParent(root,true);
                body.transform.localPosition=standing;
            }
            Object.Destroy(together.gameObject);
        }
    }
}
