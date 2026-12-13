namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFreeTimeRequest
    {
        //3fe9d8: mode8 independently reads Date flags6/7/21; it does not
        //borrow mode4 meal/travel permissions or mode7 media ownership.
        public static LovePlusLoverFreeTimeRequest ForGirlRoom(uint girl, LovePlusLoverDateScriptState date)
        {
            var flags = new byte[17];
            if (date != null)
            {
                flags[9] = unchecked((byte)(date.GetFlag(6) ^ 1));
                flags[16] = unchecked((byte)(date.GetFlag(7) ^ 1));
                flags[4] = unchecked((byte)(date.GetFlag(21) ^ 1));
            }
            return new LovePlusLoverFreeTimeRequest(girl,unchecked((short)(date?.Hunger ?? 0)),flags,8);
        }
    }
}
