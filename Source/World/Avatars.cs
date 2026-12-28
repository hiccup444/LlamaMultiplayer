using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LlamaCoop
{
    internal sealed class Avatars
    {
        static readonly HarmonyLib.AccessTools.FieldRef<PlayerMovement,Vector3> standing=
            HarmonyLib.AccessTools.FieldRefAccess<PlayerMovement,Vector3>("playerImageBasePos");

        sealed class Puppet
        {
            internal GameObject root;
            internal Player player;
            internal Nameplate name;
            internal Animator body;
            internal bool female;
            internal int pose=-1;
            internal Rider ride;
            internal GameObject water;

            internal void Draw(Member person,GenericAnimal mount,PlayerMovement hero)
            {
                if(ride!=null && (!mount || ride.horse!=mount))
                {
                    ride.Remove();
                    ride=null;
                    root.transform.position=new Vector3(person.x,person.y,0);
                    pose=-1;
                }
                if(mount && ride==null)
                {
                    ride=new Rider(mount,root.transform,body,gear.Find(g=>g.bodyPart=="bottoms"));
                    pose=-1;
                }
                bool wading=person.wet && !mount;
                if(wading && !water)
                {
                    var image=hero.transform.Find("PlayerImage");
                    var source=image.Find("Water");
                    if(source)
                    {
                        water=Object.Instantiate(source.gameObject,body.transform,false);
                        var mask=water.GetComponent<WaterScript>();
                        if(mask && mask.targetRenderer==image.GetComponent<SpriteRenderer>())
                            mask.targetRenderer=body.GetComponent<SpriteRenderer>();
                    }
                }
                if(water && water.activeSelf!=wading)water.SetActive(wading);
                var dir=DirectionExtension.ToVector2((Direction)person.direction);
                if(dir==Vector2.zero)dir=Vector2.down;
                if(ride!=null)dir=ride.Draw(dir,person.wet);
                else
                {
                    var t=root.transform;
                    var to=new Vector3(person.x,person.y,0);
                    t.position=Street.Contains(t.position)!=Street.Contains(to)?to:
                        Vector3.Lerp(t.position,to,1-Mathf.Exp(-24*Time.unscaledDeltaTime));
                }
                Pose(mount?(int)PlayerState.sit:person.pose);
                Move(dir,!mount && person.moving);
            }
            internal void Move(Vector2 direction,bool moving)
            {
                body.SetFloat("moveX",direction.x);
                body.SetFloat("moveY",direction.y);
                body.SetBool("moving",moving);
                foreach(var part in gear)
                {
                    if(!part.gameObject.activeSelf)continue;
                    part.SetXAndY(direction.x,direction.y);
                    part.SetMoving(moving);
                }
            }

            internal void Pose(int next)
            {
                if(pose==next)return;
                pose=next;
                bool sit=next==(int)PlayerState.sit;
                bool working=next==(int)PlayerState.attack;
                body.SetBool("sit",sit);
                body.SetBool("attacking",working);
                foreach(var part in gear)
                {
                    part.SetSit(sit);
                    part.SetAttack(working);
                }
            }
            internal string look;
            internal readonly List<PlayerGearSocket> gear=new List<PlayerGearSocket>();
            internal void Remove()
            {
                ride?.Remove();
                if(root) Object.Destroy(root);
                if(player) Object.Destroy(player);
            }
        }
        readonly Dictionary<string,Puppet> players=new Dictionary<string,Puppet>();
        readonly List<string> gone=new List<string>();
        readonly List<Rect> taken=new List<Rect>(15);

        internal void Clear(){foreach(var p in players.Values)p.Remove();players.Clear();}
        Puppet Make(Session s,Member p,bool showName=true)
        {
            var hero=s.hero;
            var copy=new Puppet{root=new GameObject("Visiting farmer"),player=Object.Instantiate(hero.player),look=p.look,female=p.female};
            copy.root.transform.position=new Vector3(p.x,p.y,0);
            copy.player.female=p.female;
            copy.player.appearance=JsonUtility.FromJson<Player.Appearance>(p.look);
            var image=hero.transform.Find("PlayerImage");
            var body=new GameObject("Body");
            body.transform.SetParent(copy.root.transform,false);
            body.transform.localPosition=hero.riddenAnimal?hero.transform.TransformVector(standing(hero)):image.position-hero.transform.position;
            body.transform.localScale=image.lossyScale;
            var skin=body.AddComponent<SpriteRenderer>();
            var source=image.GetComponent<SpriteRenderer>();
            skin.sharedMaterial=source.sharedMaterial;
            skin.sortingLayerID=source.sortingLayerID;
            skin.sprite=source.sprite;
            skin.color=hero.colors.colorDictionary[copy.player.appearance.skinColorId].color;
            copy.body=body.AddComponent<Animator>();
            copy.body.runtimeAnimatorController=p.female?hero.femaleAnimator:hero.maleAnimator;
            // The body and clothes sort together, like PlayerImage.
            var originalGroup=image.GetComponent<SortingGroup>();
            var group=body.AddComponent<SortingGroup>();
            group.sortingLayerID=originalGroup?originalGroup.sortingLayerID:source.sortingLayerID;
            group.sortingOrder=originalGroup?originalGroup.sortingOrder:source.sortingOrder;
            skin.sortingOrder=-10;
            foreach(var original in hero.gearSockets)
            {
                if(!original || !original.animator || original.bodyPart=="ax")continue;
                var go=new GameObject(original.name);
                go.transform.SetParent(body.transform,false);
                go.transform.localPosition=original.transform.localPosition;
                go.transform.localScale=original.transform.localScale;
                var src=original.GetComponent<SpriteRenderer>();
                var sprite=go.AddComponent<SpriteRenderer>();
                sprite.sprite=src.sprite;sprite.sortingLayerID=src.sortingLayerID;sprite.sortingOrder=src.sortingOrder;
                sprite.sharedMaterial=src.sharedMaterial;
                var layer=original.GetComponent<SortingGroup>();
                var clothing=go.AddComponent<SortingGroup>();
                clothing.sortingLayerID=layer?layer.sortingLayerID:src.sortingLayerID;
                clothing.sortingOrder=layer?layer.sortingOrder:src.sortingOrder;
                var animator=go.AddComponent<Animator>();
                var old=original.animator.runtimeAnimatorController;
                animator.runtimeAnimatorController=old is AnimatorOverrideController over?over.runtimeAnimatorController:old;
                var gear=go.AddComponent<PlayerGearSocket>();
                gear.bodyPart=original.bodyPart;gear.bodyPartManager=original.bodyPartManager;
                gear.colors=original.colors;gear.player=copy.player;gear.isPlayer=false;
                gear.SetupAnimations();
                copy.gear.Add(gear);
            }
            VisitorsClothes.Dress(copy.gear,p.look);
            if(showName && s.plugin.names.Value)copy.name=new Nameplate(copy.root.transform,p.name);
            return copy;
        }
        internal Transform Guest(string id) =>
            players.TryGetValue(id,out var guest) && guest.root?guest.root.transform:null;

        internal void WalkOut(string id,Vector3 seat,float elapsed)
        {
            var guest=players[id];
            const float aisle=.4f;
            float across=aisle-seat.x;
            float distance=elapsed*7.5f;
            var pos=seat;
            pos.x=Mathf.MoveTowards(seat.x,aisle,distance);
            pos.y+=Mathf.Max(0,.19f-distance)-Mathf.Max(0,distance-Mathf.Abs(across));
            guest.root.transform.position=pos;
            guest.Move(distance<Mathf.Abs(across)?Vector2.right*Mathf.Sign(across):Vector2.down,true);
        }

        internal void Seat(Session session,string id,Vector3 position)
        {
            var person=session.people[id];
            if(string.IsNullOrEmpty(person.look))return;
            var guest=players[id]=Make(session,person,false);
            guest.root.transform.position=position;
            guest.Move(Vector2.up,false);
        }

        internal Transform Find(string id)=>players.TryGetValue(id,out var player) && player.root?player.root.transform:null;

        internal void Draw(Session session)
        {
            gone.Clear();
            foreach(var pair in players)
                if(!session.people.TryGetValue(pair.Key,out var p) || !p.Positioned || p.watching || p.area!=session.area ||
                    p.look!=pair.Value.look || p.female!=pair.Value.female)
                    gone.Add(pair.Key);
            foreach(var id in gone)
            {
                players[id].Remove();
                players.Remove(id);
            }

            taken.Clear();
            if(session.hero)taken.Add(Nameplate.Body(session.hero.transform.position));
            foreach(var pair in session.people)
            {
                var person=pair.Value;
                if(pair.Key==session.Me || !person.Positioned || person.watching || person.area!=session.area || person.look==null) continue;
                if(!players.TryGetValue(pair.Key,out var avatar)) players[pair.Key]=avatar=Make(session,person);
                GenericAnimal horse=null;
                if(person.mount is int id && session.Leader(id)==pair.Key)
                {
                    var actor=session.local.Actor(id);
                    if(actor && actor.isActiveAndEnabled && session.local.Driven(actor))horse=actor;
                }
                avatar.Draw(person,horse,session.hero);
                taken.Add(Nameplate.Body(avatar.root.transform.position));
            }
            foreach(var avatar in players.Values)avatar.name?.Place(taken);
        }
    }
}
