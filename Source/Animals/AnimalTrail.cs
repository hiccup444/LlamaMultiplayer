using UnityEngine;

namespace LlamaCoop
{
    internal struct AnimalTrail
    {
        internal const float longest=1.2f,jump=3; // seconds and map units one step can cover
        Vector2 goal,speed,pace;
        float received,stamp,span;
        bool walking;

        internal void Add(Vector2 pos,float sent,float now,bool moving)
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
                pace=Pace(pace,delta/span,moving && walking);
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

        internal Vector2 Next(Vector2 from,View screen,float now,float dt)
        {
            if(!screen.Contains(from,1.5f) || (goal-from).sqrMagnitude>2.25f)
            {
                speed=Vector2.zero;
                return AnimalMotion.Step(from,goal,screen,dt);
            }

            // Play a little behind the farm. Coast through a late update, never a long pause.
            var point=goal;
            if(span>.001f)
            {
                float age=now-received-Mathf.Min(span,.065f);
                if(!walking)age=Mathf.Min(age,0);
                else if(age>.24f)
                {
                    // Ease out if the next packet never turns up.
                    float t=Mathf.Clamp01((age-.24f)/.5f);
                    age=.24f+.5f*t*(1-.5f*t);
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
            var next=Vector2.SmoothDamp(from,point,ref speed,.09f,5f,Mathf.Min(dt,.04f));
            return AnimalMotion.Step(from,next,screen,dt);
        }
    }
}
