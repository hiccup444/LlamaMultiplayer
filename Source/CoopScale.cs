using UnityEngine;
using UnityEngine.UI;

namespace LlamaCoop
{
    // The game masks part of the window. At some resolutions there are bars on all four sides.
    internal sealed class CoopScale : CanvasScaler
    {
        Canvas game;
        float lookAgain;

        protected override void HandleScaleWithScreenSize()
        {
            if(!game && Time.unscaledTime>=lookAgain)
            {
                var match=Object.FindFirstObjectByType<CanvasMatchAdjuster>();
                if(match)game=match.GetComponent<Canvas>();
                lookAgain=Time.unscaledTime+.5f;
            }
            var size=referenceResolution;
            float fit=Mathf.Min(Screen.width/size.x,Screen.height/size.y);
            if(game)fit=Mathf.Min(fit,800*game.scaleFactor/size.x);
            SetScaleFactor(fit);
        }
    }
}
