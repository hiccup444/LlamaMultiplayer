using UnityEngine;

namespace LlamaCoop
{
    internal struct AnimalTrail
    {
        internal const float longest=1.2f,jump=3; // seconds and map units one step can cover
        Vector2 goal,speed,pace;
        float received,stamp,span;
        bool walking;
        internal bool settling { get; private set; }

        internal void Add(Vector2 pos,float sent,float now,bool moving,bool following=false)
        {
            span=sent-stamp;
            var delta=pos-goal;
            if(received==0 || span<.001f || span>longest || delta.sqrMagnitude>jump*jump)
            {
                pace=speed=Vector2.zero;
                span=0;
            }
            else
            {
                pace=following ? Vector2.ClampMagnitude(delta/span,10) : Pace(pace,delta/span,moving && walking);
            }
            goal=pos;
            walking=moving;
            received=now;
            stamp=sent;
        }

        // Whoever sends the animals works this out too, so they know what we'll guess.
        internal static Vector2 Pace(Vector2 pace,Vector2 step,bool walking)
        {
            step=Vector2.ClampMagnitude(step,3.5f);
            return !walking || Vector2.Dot(step,pace)<=0?step:Vector2.Lerp(pace,step,.8f);
        }

        internal Vector2 Next(Vector2 from,View screen,float now,float dt,bool following=false)
        {
            settling=false;
            if(!screen.Contains(from,1.5f) || !following && (goal-from).sqrMagnitude>2.25f)
            {
                speed=Vector2.zero;
                return AnimalMotion.Step(from,goal,screen,dt);
            }

            // Play a little behind the farm. Coast through a late update, never a long pause.
            var point=goal;
            if(span>.001f)
            {
                float age=now-received-Mathf.Min(span,.065f);
                float coast=following ? .24f : .14f;
                if(!walking)age=Mathf.Min(age,0);
                else if(age>coast)
                {
                    // Wandering animals slow down at the end of each short walk.
                    float brake=following ? .5f : .36f;
                    float t=Mathf.Clamp01((age-coast)/brake);
                    age=coast+brake*t*(1-.5f*t);
                }
                point+=pace*age;
            }
            // A stationary animal can move a fraction of a pixel as the camera pans.
            if(!walking && (goal-from).sqrMagnitude<.0016f)
            {
                speed=Vector2.zero;
                return from;
            }
            if(!walking && (point-from).sqrMagnitude<.00001f && speed.sqrMagnitude<.001f)return from;
            if(dt<=0)return from;
            // Followers run to catch up. Switching to the herd speed halfway through a run makes them stutter.
            if(following)return Vector2.SmoothDamp(from,point,ref speed,.13f,13f,Mathf.Min(dt,.04f));
            // A late stop can put us a few pixels ahead. Don't turn the animal around.
            var offset=point-from;
            float ahead=-Vector2.Dot(offset,pace);
            if(ahead>0 && offset.sqrMagnitude<.16f)
            {
                settling=true;
                if(walking)point+=pace*(ahead/pace.sqrMagnitude);
            }
            var next=Vector2.SmoothDamp(from,point,ref speed,settling ? .2f : .09f,5f,Mathf.Min(dt,.04f));
            return AnimalMotion.Step(from,next,screen,dt);
        }
    }
}
