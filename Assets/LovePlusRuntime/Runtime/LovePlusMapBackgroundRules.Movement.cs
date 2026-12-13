namespace LovePlus.Scenario
{
    public static partial class LovePlusMapBackgroundRules
    {
        // Native1114 spotIsIdouOr3D: 35f4d8 OR 35fd6c after the
        // dispatcher sign-extends the final argument's low16 bits.
        public static bool IsMovementOr3DBackground(uint rawBackground)
        {
            var value = unchecked((uint)(short)rawBackground);
            return value - 483 < 4 || value == 9000 ||
                value - 467 <= 15 || value - 8000 <= 5;
        }
    }
}
