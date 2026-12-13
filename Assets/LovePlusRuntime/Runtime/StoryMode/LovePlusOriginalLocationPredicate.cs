using System;
namespace LovePlus.Scenario
{
    /// <summary>72a6fc accepts a signed current parameter. Callers decide whether
    /// that parameter is an action variant or an actual map identifier.</summary>
    public static class LovePlusOriginalLocationPredicate
    {
        //35ff80's original7dfb7c rows, field+6. Other values have kind0.
        private static readonly int[] Kind1 = {11,111,212,313,410,610,14,106,211,312,409,609,607,20,116,206,317,415,614,21,117,218,318,408,615};
        private static readonly int[] Kind2 = {16,110,214,314,411,611,17,109,215,315,412,612,18,114,216,316,413,605,19,115,217,310,414,613,12,13,207,307,308,407,601,606,11301,305,10801,202,507};
        public static bool Matches(uint argument, short current, short operand)
        {
            var matched = false;
            if (current != -1)
            {
                switch (argument)
                {
                    case 0: case 100: case 200: case 300: case 400: case 600:
                        matched = LovePlusMapAreaRules.Area(unchecked((uint)current)) == argument / 100; break;
                    case 700: matched = Array.IndexOf(Kind1, (int)current) >= 0; break;
                    case 701: matched = Array.IndexOf(Kind2, (int)current) >= 0; break;
                    case 702: matched = Array.IndexOf(Kind1, (int)current) < 0 && Array.IndexOf(Kind2, (int)current) < 0; break;
                    default: matched = current == unchecked((short)argument); break;
                }
            }
            return matched != (operand == 1);
        }
    }
}
