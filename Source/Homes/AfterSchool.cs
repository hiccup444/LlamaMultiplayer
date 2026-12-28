using UnityEngine;

namespace LlamaCoop
{
    static class AfterSchool
    {
        static readonly float[] across={-1.15f,1.15f,-2.30f,2.30f};
        static readonly Vector2[] library={
            new Vector2(7.55f,7.16f),new Vector2(11.30f,7.16f),new Vector2(6.35f,7.16f),new Vector2(12.50f,7.16f),
            new Vector2(8.75f,7.16f),new Vector2(13.70f,7.16f),new Vector2(8.10f,5.96f),new Vector2(11.10f,5.96f)
        };

        internal static Vector2 Library(int number)=>library[number%library.Length];

        internal static Vector2 Town(Youngster kid,CharacterPath arrive,CharacterPath leave)
        {
            // Robert, Oliver and Judy already use the middle of these groups.
            int n=kid.afterSchool;
            float row=n/across.Length*1.32f;
            if(arrive.walkAround)
            {
                // Meet below the farmhouse and the fair stalls, above the road and at the park.
                bool below=kid.personality==0 || kid.personality==2 && !leave.walkAround;
                row=(below?-1:1)*(1.1f+row);
            }
            return arrive.FinalDest()+new Vector2(across[n%across.Length],row);
        }
    }
}
